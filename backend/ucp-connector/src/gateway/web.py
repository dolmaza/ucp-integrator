"""The platform: server-rendered, Georgian-first pages for the shopper's account, addresses, cards, offers and purchases."""

import secrets
from datetime import UTC, datetime, timedelta
from pathlib import Path
from urllib.parse import quote

from fastapi import APIRouter, HTTPException, Request
from fastapi.responses import FileResponse, HTMLResponse, RedirectResponse, Response
from fastapi.templating import Jinja2Templates

from gateway.firewall import FirewallBlock
from gateway import payments
from gateway.vault import VaultError

SESSION_COOKIE, CSRF_COOKIE = "gw_session", "gw_csrf"
SESSION_LIFETIME = timedelta(days=7)

REASONS_KA = {
    "not_ready": "მაღაზიამ შეკვეთა ვერ მოამზადა",
    "no_wallet_payment": "მაღაზია ბარათის ტოკენით გადახდას არ იღებს",
}
STATUS_KA = {
    "pending": "მოლოდინში", "accepted": "დადასტურდა", "rejected": "უარყოფილია", "changed": "შეიცვალა", "valid": "",
    "paid": "გადახდილია", "declined": "უარყოფილია ბანკის მიერ",
    "requires_action": "გადახდა უნდა დასრულდეს მაღაზიის გვერდზე", "failed": "ვერ შესრულდა",
}

STATIC_DIR = (Path(__file__).parent / "static").resolve()
templates = Jinja2Templates(directory=Path(__file__).parent / "templates")
templates.env.globals |= {"reasons_ka": REASONS_KA, "status_ka": STATUS_KA}


class LoginRequired(Exception):
    def __init__(self, next_path: str):
        self.next_path = next_path


def build_router(app_state) -> APIRouter:
    router = APIRouter()
    db, vault, service, settings = app_state.db, app_state.vault, app_state.service, app_state.settings

    @router.get("/static/{asset_path:path}", include_in_schema=False)
    async def static_asset(asset_path: str):
        candidate = (STATIC_DIR / asset_path).resolve()
        if not candidate.is_relative_to(STATIC_DIR) or not candidate.is_file():
            raise HTTPException(404)
        media_types = {".css": "text/css; charset=utf-8", ".svg": "image/svg+xml", ".js": "text/javascript; charset=utf-8"}
        return FileResponse(
            candidate,
            media_type=media_types.get(candidate.suffix.lower()),
            headers={"Cache-Control": "public, max-age=3600"},
        )

    # Sessions and CSRF --------------------------------------------------------------------------------------------

    def user_of(request: Request) -> str | None:
        session_id = request.cookies.get(SESSION_COOKIE)
        if not session_id:
            return None
        row = db.execute("SELECT user_id, expires_at FROM sessions WHERE id = ?", (session_id,)).fetchone()
        if row is None or datetime.fromisoformat(row["expires_at"]) < datetime.now(UTC):
            return None
        return row["user_id"]

    def require_user(request: Request) -> str:
        user_id = user_of(request)
        if user_id is None:
            raise LoginRequired(request.url.path)
        return user_id

    async def form(request: Request) -> dict[str, str]:
        data = {k: str(v) for k, v in (await request.form()).items()}
        cookie = request.cookies.get(CSRF_COOKIE, "")
        if not cookie or not secrets.compare_digest(cookie, data.pop("csrf", "")):
            raise HTTPException(403, "CSRF token missing or wrong")
        return data

    def page(request: Request, name: str, status_code: int = 200, **context) -> Response:
        csrf = request.cookies.get(CSRF_COOKIE) or secrets.token_urlsafe(24)
        user_id = user_of(request)
        user_email = None
        pending_count = 0
        if user_id:
            try:
                user_email = vault.email(user_id)
            except Exception:
                user_email = None
            row = db.execute("SELECT COUNT(*) FROM offers WHERE user_id = ? AND status = 'pending'", (user_id,)).fetchone()
            pending_count = row[0] if row else 0
        context |= {"csrf": csrf, "user": user_id, "user_email": user_email, "pending_count": pending_count, "nav": name}
        response = templates.TemplateResponse(request, f"{name}.html", context, status_code=status_code)
        if request.cookies.get(CSRF_COOKIE) != csrf:
            response.set_cookie(CSRF_COOKIE, csrf, httponly=True, secure=True, samesite="strict")
        return response

    def redirect(path: str) -> RedirectResponse:
        return RedirectResponse(path, status_code=303)

    def start_session(user_id: str, next_path: str) -> RedirectResponse:
        session_id = secrets.token_urlsafe(32)
        db.execute(
            "INSERT INTO sessions (id, user_id, expires_at) VALUES (?, ?, ?)",
            (session_id, user_id, (datetime.now(UTC) + SESSION_LIFETIME).isoformat()),
        )
        response = redirect(next_path if next_path.startswith("/") and not next_path.startswith("//") else "/")
        response.set_cookie(SESSION_COOKIE, session_id, httponly=True, secure=True, samesite="strict", max_age=int(SESSION_LIFETIME.total_seconds()))
        return response

    # Account ------------------------------------------------------------------------------------------------------

    @router.get("/login", response_class=HTMLResponse)
    async def login_page(request: Request, next: str = "/"):
        return page(request, "login", next=next)

    @router.post("/login")
    async def login(request: Request):
        data = await form(request)
        user_id = vault.authenticate(data.get("email", ""), data.get("password", ""))
        if user_id is None:
            return page(request, "login", status_code=401, error="ელფოსტა ან პაროლი არასწორია.", next=data.get("next", "/"))
        return start_session(user_id, data.get("next", "/"))

    @router.get("/register", response_class=HTMLResponse)
    async def register_page(request: Request):
        return page(request, "register")

    @router.post("/register")
    async def register(request: Request):
        data = await form(request)
        try:
            user_id = vault.create_user(data.get("email", ""), data.get("password", ""))
        except VaultError as error:
            message = "ეს ელფოსტა უკვე რეგისტრირებულია." if str(error) == "email_taken" else "შეიყვანე ელფოსტა და მინიმუმ 8-სიმბოლოიანი პაროლი."
            return page(request, "register", status_code=400, error=message)
        return start_session(user_id, "/")

    @router.post("/logout")
    async def logout(request: Request):
        await form(request)
        db.execute("DELETE FROM sessions WHERE id = ?", (request.cookies.get(SESSION_COOKIE, ""),))
        response = redirect("/login")
        response.delete_cookie(SESSION_COOKIE)
        return response

    # Dashboard and connector ----------------------------------------------------------------------------------------

    def dashboard(request: Request, user_id: str, token: str | None = None):
        recent_purchases = service.purchases(user_id, limit=5)
        purchases_count = db.execute("SELECT COUNT(*) FROM purchases WHERE user_id = ?", (user_id,)).fetchone()[0]
        return page(
            request, "dashboard", token=token, has_token=vault.has_connector_token(user_id),
            connector_url=f"{settings.public_base_url.rstrip('/')}/mcp/{token}" if token else None,
            pending=[o for o in service.offers(user_id) if o["status"] == "pending"],
            addresses_count=len(vault.addresses(user_id)), cards_count=len(vault.cards(user_id)),
            purchases_count=purchases_count, recent_purchases=recent_purchases,
        )

    @router.get("/", response_class=HTMLResponse)
    async def home(request: Request):
        return dashboard(request, require_user(request))

    @router.post("/connector/token")
    async def new_token(request: Request):
        user_id = require_user(request)
        await form(request)
        return dashboard(request, user_id, token=vault.issue_connector_token(user_id))

    @router.post("/connector/revoke")
    async def revoke_token(request: Request):
        user_id = require_user(request)
        await form(request)
        vault.revoke_connector_token(user_id)
        return redirect("/")

    # Addresses and cards -------------------------------------------------------------------------------------------

    @router.get("/addresses", response_class=HTMLResponse)
    async def addresses_page(request: Request, edit: str | None = None):
        return page(request, "addresses", addresses=vault.addresses(require_user(request)), edit_label=edit, edit_form=None)

    @router.post("/addresses")
    async def add_address(request: Request):
        user_id = require_user(request)
        data = await form(request)
        try:
            vault.add_address(user_id, data.pop("label", ""), data, default=data.get("default") == "on")
        except VaultError as error:
            message = "ეს სახელი უკვე გამოყენებულია." if str(error) == "label_taken" else "შეამოწმე სახელი და მისამართი."
            return page(request, "addresses", status_code=400, addresses=vault.addresses(user_id), edit_label=None, edit_form=None, error=message)
        return redirect("/addresses")

    @router.post("/addresses/{label}/edit")
    async def edit_address(request: Request, label: str):
        user_id = require_user(request)
        data = await form(request)
        new_label = data.pop("label", "")
        is_default = data.get("default") == "on"
        try:
            vault.update_address(user_id, label, new_label, data, default=is_default)
        except VaultError as error:
            if str(error) == "address_not_found":
                raise HTTPException(404) from error
            message = "ეს სახელი უკვე გამოყენებულია." if str(error) == "label_taken" else "შეამოწმე სახელი და მისამართი."
            edit_form = {**data, "label": new_label, "default": is_default}
            return page(
                request, "addresses", status_code=400, addresses=vault.addresses(user_id),
                edit_label=label, edit_form=edit_form, error=message,
            )
        return redirect("/addresses")

    @router.post("/addresses/{label}/delete")
    async def delete_address(request: Request, label: str):
        user_id = require_user(request)
        await form(request)
        vault.delete_address(user_id, label)
        return redirect("/addresses")

    @router.post("/addresses/{label}/default")
    async def default_address(request: Request, label: str):
        user_id = require_user(request)
        await form(request)
        vault.set_default_address(user_id, label)
        return redirect("/addresses")

    @router.get("/cards", response_class=HTMLResponse)
    async def cards_page(request: Request):
        return page(request, "cards", cards=vault.cards(require_user(request)))

    @router.post("/cards")
    async def add_card(request: Request):
        """Sandbox tokenization: only the card's payment token, brand and last four digits are kept."""
        user_id = require_user(request)
        data = await form(request)
        try:
            token, brand, last4 = payments.tokenize(data.get("number", ""), data.get("expiry", ""), data.get("cvc", ""))
            vault.add_card(user_id, data.get("label", ""), brand, last4, token, default=data.get("default") == "on")
        except (payments.PaymentError, VaultError):
            return page(request, "cards", status_code=400, cards=vault.cards(user_id), error="ბარათი ვერ დაემატა. გამოიყენე სატესტო ბარათი.")
        return redirect("/cards")

    @router.post("/cards/{label}/delete")
    async def delete_card(request: Request, label: str):
        user_id = require_user(request)
        await form(request)
        vault.delete_card(user_id, label)
        return redirect("/cards")

    @router.post("/cards/{label}/default")
    async def default_card(request: Request, label: str):
        user_id = require_user(request)
        await form(request)
        vault.set_default_card(user_id, label)
        return redirect("/cards")

    # Offers and purchases ----------------------------------------------------------------------------------

    @router.get("/offers/{offer_id}", response_class=HTMLResponse)
    async def offer_page(request: Request, offer_id: str):
        user_id = require_user(request)
        try:
            offer = service.offer(user_id, offer_id)
        except FirewallBlock as error:
            raise HTTPException(404) from error
        return page(request, "offer", offer=offer)

    @router.post("/offers/{offer_id}/accept/{option}")
    async def accept_offer(request: Request, offer_id: str, option: int):
        """The platform's Accept: login and CSRF stand in for the card's one-time token."""
        user_id = require_user(request)
        await form(request)
        try:
            result, _ = await service.accept(user_id, offer_id, option, token=None)
        except FirewallBlock as error:
            raise HTTPException(404 if error.code in ("unknown_id", "unknown_option") else 409, error.message) from error
        if result["outcome"] == "requires_action" and result["offer"]["purchase"].get("continue_url"):
            return redirect(result["offer"]["purchase"]["continue_url"])
        return redirect(f"/offers/{offer_id}")

    @router.post("/offers/{offer_id}/reject")
    async def reject_offer(request: Request, offer_id: str):
        user_id = require_user(request)
        await form(request)
        try:
            await service.reject(user_id, offer_id)
        except FirewallBlock as error:
            raise HTTPException(404) from error
        return redirect(f"/offers/{offer_id}")

    @router.get("/purchases", response_class=HTMLResponse)
    async def purchases_page(request: Request):
        return page(request, "purchases", purchases=service.purchases(require_user(request), limit=100))

    return router


def login_redirect(request: Request, error: LoginRequired) -> RedirectResponse:
    return RedirectResponse(f"/login?next={quote(error.next_path)}", status_code=303)

