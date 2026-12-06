"""The person's steps through the user-door pages [N13, P11].

Deciding limits and approvals is done here only with `--auto-approve`. Reading `/audit`
at the end of every scenario and arming the decline switch on `/demo` (D4 row 24) use
the demo session in every run.

It acts as a browser would: sign in with the demo name and password, read the CSRF
token and every hidden field from the page's form, and press the button by its text
("Allow these limits", "Approve this one purchase", "Save a card", "Decline the next
charge"). Reading the form instead of naming its fields keeps it working whatever field
and button names the page tasks choose; only the sign-in fields (`name`, `password`,
`csrf_token`, `next`) and the button words of part 03 section 9.7 are relied on.
"""

from collections.abc import Callable
from dataclasses import dataclass, field
from html.parser import HTMLParser
from urllib.parse import urljoin, urlsplit

import httpx2

from mock_client.output import StepFailed

# Words of the layer's pages (part 03 section 9.7; T22's `/demo`, T24's `/audit`).
AUDIT_VERIFIED = "Chain verified: yes"
DECLINE_BUTTON = "Decline the next charge"
DECLINE_ARMED = "armed for the next charge"


@dataclass
class Button:
    name: str | None
    value: str
    text: str
    disabled: bool


@dataclass
class Form:
    action: str
    method: str
    fields: dict[str, str] = field(default_factory=dict)
    buttons: list[Button] = field(default_factory=list)

    def button(self, words: str) -> Button | None:
        for button in self.buttons:
            if words.lower() in button.text.lower():
                return button
        return None


class _FormParser(HTMLParser):
    def __init__(self) -> None:
        super().__init__(convert_charrefs=True)
        self.forms: list[Form] = []
        self._form: Form | None = None
        self._button: Button | None = None

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        a = {name: value or "" for name, value in attrs}
        if tag == "form":
            self._form = Form(a.get("action", ""), a.get("method", "get").lower())
            self.forms.append(self._form)
        elif self._form is None:
            return
        elif tag == "input":
            kind = a.get("type", "text").lower()
            if kind == "submit":
                self._form.buttons.append(
                    Button(a.get("name"), a.get("value", ""), a.get("value", ""), "disabled" in a)
                )
            elif "name" in a and kind not in {"checkbox", "radio"}:
                self._form.fields[a["name"]] = a.get("value", "")
        elif tag == "button" and a.get("type", "submit").lower() == "submit":
            self._button = Button(a.get("name"), a.get("value", ""), "", "disabled" in a)
            self._form.buttons.append(self._button)

    def handle_endtag(self, tag: str) -> None:
        if tag == "button":
            self._button = None
        elif tag == "form":
            self._form = None

    def handle_data(self, data: str) -> None:
        if self._button is not None:
            self._button.text = " ".join(f"{self._button.text} {data}".split())


def forms_of(html: str) -> list[Form]:
    """Every form of a page with its fields and submit buttons."""
    parser = _FormParser()
    parser.feed(html)
    return parser.forms


class Person:
    """The person at the user door. `layer` is an `httpx2.AsyncClient` whose `base_url` is
    the layer; it keeps the session cookie. Addresses from the layer (`confirm_url`,
    `approval_url`) are reduced to their path, because they carry `PUBLIC_BASE_URL`,
    which is not the address the mock client reaches the layer at inside compose."""

    def __init__(self, layer: httpx2.AsyncClient, *, user: str, password: str) -> None:
        self.layer = layer
        self.user = user
        self.password = password

    async def sign_in(self) -> None:
        page = await self.layer.get("/login")
        form = _form_with(page, "/login", lambda f: "password" in f.fields)
        data = form.fields | {"name": self.user, "password": self.password}
        response = await self.layer.post(urljoin("/login", form.action), data=data)
        if response.status_code != 303 or _is_login(response.headers.get("location", "")):
            raise StepFailed(
                f"sign-in refused (HTTP {response.status_code}); check DEMO_USER and DEMO_PASSWORD"
            )

    async def allow_limits(self, confirm_url: str) -> None:
        """Open the limits page and press "Allow these limits"; saves a card first when the
        page asks for one (simulated card mode only)."""
        path = _path(confirm_url)
        form = await self._form_for(path, "Allow")
        if form is None:
            await self.save_card()
            form = await self._form_for(path, "Allow")
        if form is None:
            raise StepFailed(f"the page {path} has no enabled Allow button")
        await self._press(path, form, "Allow")

    async def approve(self, approval_url: str) -> None:
        """Open the approval page and press "Approve this one purchase"."""
        path = _path(approval_url)
        form = await self._form_for(path, "Approve")
        if form is None:
            raise StepFailed(f"the page {path} has no enabled Approve button")
        await self._press(path, form, "Approve")

    async def save_card(self) -> None:
        """Press "Save a card" on `/card`. In real card mode the layer sends the browser to
        Flitt's 3-D Secure page, which a script cannot pass: the step fails and says so."""
        form = await self._form_for("/card", "Save")
        if form is None:
            raise StepFailed("the card page has no Save button")
        response = await self._submit("/card", form, "Save")
        location = response.headers.get("location", "")
        if urlsplit(location).netloc and not location.startswith(str(self.layer.base_url)):
            raise StepFailed("real card mode: save a card in the browser at /card, then run again")

    async def read_audit(self) -> bool:
        """Open `/audit` and say whether it shows "Chain verified: yes" (part 04 9.5)."""
        return AUDIT_VERIFIED in await self.page("/audit")

    async def arm_decline(self) -> None:
        """Arm the decline switch on `/demo` as a person would (D4 row 24): press "Decline
        the next charge", or leave it when the page already says it is armed."""
        form = await self._form_for("/demo", DECLINE_BUTTON)
        if form is not None:
            await self._press("/demo", form, DECLINE_BUTTON)
        if DECLINE_ARMED not in await self.page("/demo"):
            raise StepFailed("the demo page does not show the decline switch armed")

    async def page(self, path: str) -> str:
        """The HTML of a signed-in page; signs in first when the page sends the browser to
        `/login`."""
        response = await self.layer.get(path)
        if response.status_code == 303 and _is_login(response.headers.get("location", "")):
            await self.sign_in()
            response = await self.layer.get(path)
        if response.status_code != 200:
            raise StepFailed(f"the page {path} answered HTTP {response.status_code}")
        return response.text

    async def _form_for(self, path: str, words: str) -> Form | None:
        """The form of `path` whose enabled submit button says `words`; signs in first when
        the page sends the browser to `/login`."""
        for form in forms_of(await self.page(path)):
            button = form.button(words)
            if button is not None and not button.disabled:
                return form
        return None

    async def _press(self, path: str, form: Form, words: str) -> None:
        response = await self._submit(path, form, words)
        if response.status_code != 303:
            raise StepFailed(f"pressing {words!r} on {path} answered HTTP {response.status_code}")

    async def _submit(self, path: str, form: Form, words: str) -> httpx2.Response:
        button = form.button(words)
        data = dict(form.fields)
        if button is not None and button.name:
            data[button.name] = button.value
        return await self.layer.post(urljoin(path, form.action or path), data=data)


def _form_with(page: httpx2.Response, path: str, test: Callable[[Form], bool]) -> Form:
    if page.status_code != 200:
        raise StepFailed(f"the page {path} answered HTTP {page.status_code}")
    for form in forms_of(page.text):
        if test(form):
            return form
    raise StepFailed(f"the page {path} has no sign-in form")


def _path(url: str) -> str:
    parts = urlsplit(url)
    return parts.path + (f"?{parts.query}" if parts.query else "")


def _is_login(location: str) -> bool:
    return urlsplit(location).path == "/login"
