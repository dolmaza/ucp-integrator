# UCP Integrator & AI Connector

> 🇬🇪 ქართული (ძირითადი) · 🇬🇧 [English version](README.en.md)

სრული აგენტური კომერციისა და გადახდების პლატფორმა ქართული ელ-კომერციისთვის — შექმნილი **GAIA ეროვნული AI ჰაკათონისთვის (დეკემბერი, 2026)**.

რეპოზიტორია აერთიანებს ორ დამოუკიდებელ, ერთმანეთთან **UCP (`2026-08-25`)** და **RFC 9421** ხელმოწერებით დაკავშირებულ კომპონენტს:
- **UCP Integrator** (მაღაზიის მხარე) — გეითვეი, რომელიც ნებისმიერ არსებულ ონლაინ მაღაზიას (WooCommerce ან REST პლატფორმა) აკავშირებს AI აგენტებთან **Universal Commerce Protocol** (`2026-08-25`) და **AP2** მანდატების სტანდარტით ისე, რომ კატალოგის, კალათის, ფასების, მარაგის, შეკვეთებისა და გადახდის წყარო თავად მაღაზია რჩება.
- **AI Connector (`backend/ucp-connector/`)** (მომხმარებლისა და აგენტის მხარე) — MCP გეითვეი, რომელსაც მომხმარებელი claude.ai-ში (ან სხვა MCP კლიენტში) ამატებს როგორც Custom Connector-ს. ჩატში Claude ეძებს მაღაზიის UCP კატალოგში, ეკითხება მხოლოდ მნიშვნელოვანს და აჩვენებს შეთავაზების ბარათს (1–3 ვარიანტით). მომხმარებელი თავად აჭერს **დადასტურებას (Accept)**; მაღაზია ქმნის შეკვეთას და თანხას მისი PSP ჭრის. Claude ვერასდროს ხედავს ბარათის მონაცემებს, მისამართს, სახელს, ელფოსტას ან ტელეფონს და თავად ვერ იხდის.

![პრობლემა: ყველა მაღაზია თავის დიალექტზე საუბრობს](docs/images/readme-problem.png)

![გადაწყვეტა: ერთი UCP გეითვეი ნებისმიერი პლატფორმისთვის](docs/images/readme-solution.png)

![როგორ მუშაობს: ერთი შეკვეთა თავიდან ბოლომდე](docs/images/readme-flow.png)

დემო ვიდეო (2 წთ, ქართულად): [`docs/demo-video/`](docs/demo-video/README.md)

## სისტემის დიზაინი და არქიტექტურა

აგენტი (Claude ან სხვა MCP კლიენტი), მომხმარებლის MCP გეითვეი (`backend/ucp-connector/`), მაღაზიის UCP ინტეგრატორი (`backend/ucp-integrator-api/`) და მაღაზიის პლატფორმა + PSP მკაფიოდ გამიჯნულია ერთმანეთისგან. ყველაფერი, რაც ფულს, ავტორიზაციას ან პირად მონაცემებს ეხება, LLM-ის გარეთ, დეტერმინისტული ლოგიკით სრულდება.

```mermaid
flowchart LR
    subgraph Shopper["მომხმარებელი"]
        C["Claude claude.ai-ზე<br/>ან სხვა MCP კლიენტი"]
        K["შეთავაზების ბარათი<br/>MCP App ჩატში"]
        B["ბრაუზერი"]
    end

    subgraph Connector["AI Connector (backend/ucp-connector/ · Python)"]
        MCP["MCP სერვერი<br/>/mcp/&lt;token&gt;"]
        SVC["სავაჭრო სერვისი<br/>შეთავაზებები, checkout, Accept"]
        V[("Vault<br/>AES-GCM")]
        WEB["პლატფორმის UI<br/>მისამართები, ბარათები, შესყიდვები"]
        MC["UCP კლიენტი<br/>RFC 9421 ორმხრივი ხელმოწერა"]
    end

    subgraph Integrator["UCP Integrator (.NET 10 + React 19)"]
        UAPI["UCP API<br/>/.well-known/ucp · /ucp/v1 · MCP · OAuth"]
        ENG["Connector Engine<br/>Declarative REST · WooCommerce · AP2"]
        WRK["Worker + RabbitMQ<br/>Outbox · Order Webhooks"]
        IDB[("Postgres + Redis")]
        AUI["Admin UI<br/>(ka / en)"]
    end

    STORE["ონლაინ მაღაზია + PSP<br/>WooCommerce / Mock Shop"]

    C -->|"ინსტრუმენტები, მხოლოდ იარლიყები"| MCP
    K -->|"Accept: მხოლოდ ბარათის ინსტრუმენტი + ერთჯერადი ტოკენი"| MCP
    MCP --> SVC
    SVC --> V
    SVC -->|"პირადი მონაცემები და ბარათის ტოკენი სერვერზე ივსება"| MC
    MC <-->|"ხელმოწერილი UCP: კატალოგი, checkout, /complete, შეკვეთები"| UAPI
    B --> WEB --> SVC & V

    UAPI --> ENG --> STORE
    UAPI --> IDB
    UAPI --> WRK
    WRK --> IDB
    AUI --> UAPI
```

1. **მაღაზიის დაკავშირება (UCP Integrator):** მაღაზიის ადმინისტრატორი Admin UI-ში აკონფიგურირებს კონექტორს (Generic REST ან WooCommerce), რთავს wallet გადახდის handler-ს და ამტკიცებს სანდო AI აგენტის `/.well-known/ucp` პროფილს.
2. **მომხმარებლის მომზადება (AI Connector):** მომხმარებელი რეგისტრირდება `backend/ucp-connector/` პლატფორმაზე, ინახავს მისამართებს და სენდბოქს ბარათებს (ინახება მხოლოდ გადახდის ტოკენი) და იღებს პერსონალურ კონექტორის ბმულს `https://<host>/mcp/<token>`.
3. **ძიება და შეთავაზება:** ჩატში Claude ეძებს მაღაზიის UCP კატალოგში, ეკითხება მხოლოდ იმას, რაც ამ პროდუქტს სჭირდება (ზომა, მასალა, ბიუჯეტი) და იძახებს `propose_options`-ს 1–3 პროდუქტით. გეითვეი თითოეულზე ქმნის რეალურ UCP checkout-ს და მყიდველისა და მისამართის მონაცემებს სერვერზე ავსებს.
4. **ადამიანის დადასტურება (Human-in-the-loop) და `/complete`:** ჩატში გამოჩნდება MCP App ბარათი. **Accept** არის აპლიკაციის-მხოლოდ (`visibility: ["app"]`) ინსტრუმენტი ერთჯერადი ტოკენით, რომელსაც მოდელი ვერ ხედავს. Accept-ზე გეითვეი თავიდან კითხულობს checkout-ს; თუ ფასი ან შემადგენლობა არ შეცვლილა, იძახებს ინტეგრატორის `POST /checkout-sessions/{id}/complete`-ს ბარათის ტოკენით. მაღაზია ქმნის შეკვეთას და თანხას მისი PSP ჭრის; დანარჩენი ვარიანტების checkout-ები უქმდება.
5. **შეკვეთის სტატუსი და აუდიტი:** `get_purchase_status` კითხულობს მაღაზიის შეკვეთას (`GET /orders/{id}`: პოზიციები, მიწოდება, გაუქმება, Refund). ყველა UCP მოთხოვნა და პასუხი ორმხრივად ხელმოწერილია RFC 9421-ით, ხოლო აგენტის ტრაფიკი და აუდიტის ლოგი ჩანს UCP Integrator-ის Admin UI-ში.

## როგორ აგვარებს კონკრეტულად AI ამოცანას

AI (Claude ან სხვა MCP კლიენტი) ასრულებს მხოლოდ იმ ნაწილს, რასაც მსჯელობა სჭირდება:
- იგებს თავისუფალი ტექსტით (ქართულად ან ინგლისურად) დაწერილ მოთხოვნას და ცოცხალი კატალოგის მიხედვით წყვეტს, რომელი დამაზუსტებელი კითხვებია საჭირო;
- დინამიურად ეძებს, ადარებს პროდუქტებს და ირჩევს 1–3 ვარიანტს, თითოეული არჩევანის დასაბუთებით;
- მართავს შეცდომის სცენარებს (უარყოფილი ბარათი, მიუწვდომელი პროდუქტი, ფასის ცვლილება) წინასწარ გაწერილი სცენარების გარეშე.

პირად მონაცემებს, ბარათის ტოკენს, Accept-ს, ორმხრივ RFC 9421 ხელმოწერებს, AP2/UCP კონტრაქტის ვალიდაციასა და გადახდის შესრულებას **დეტერმინისტული კოდი** მართავს LLM-ისგან დამოუკიდებლად.

**რატომ UCP + MCP ქართული ბაზრისთვის:** გლობალური აგენტური ვაჭრობის გადაწყვეტები Stripe/Visa/Mastercard ინფრასტრუქტურაზეა მიბმული. **UCP** კომერციულ ფენას (კატალოგი, checkout, მიწოდება, ფასდაკლება, შეკვეთები, ხელმოწერილი მოთხოვნები) გადახდის არხისგან აშორებს: `ucp-integrator` ნებისმიერ ქართულ მაღაზიას UCP-ზე გადაიყვანს, ხოლო `backend/ucp-connector/` მას Claude-თან აკავშირებს მაღაზიის საკუთარი PSP-ით.

## რა არის რეალური და რა არის Mock/სატესტო

| კომპონენტი | სტატუსი |
| --- | --- |
| UCP Integrator API & Worker (`.NET 10`), `/.well-known/ucp`, UCP REST & MCP ტრანსპორტი, `/complete`, შეკვეთები, OAuth Identity Linking, Outbox/Webhooks | **რეალური** (გადის UCP ოფიციალურ conformance ტესტებს CI-ში) |
| Declarative HTTP Connector, WooCommerce ადაპტერი და PHP Companion Plugin, React 19 Admin UI (ka/en) | **რეალური** |
| AI Connector (`backend/ucp-connector/`): MCP სერვერი (Streamable HTTP), MCP App შეთავაზების ბარათი, AES-GCM Vault, RFC 9421 ორმხრივი ხელმოწერა, `/.well-known/ucp` პროფილი | **რეალური** |
| მაღაზია ინტეგრატორის უკან | სატესტო რეფერენს მაღაზია (`backend/ucp-integrator-mock-shop`, REST API + გადახდები + webhook-ები) და WooCommerce dev-სტეკი CI-ში |
| გადახდები | **სენდბოქსი.** სატესტო ბარათები გარდაიქმნება გადახდის ტოკენად; ინტეგრატორის wallet handler ტოკენს გადასცემს მაღაზიის გადახდის ეტაპს (`4000 0000 0000 0002` იწვევს უარყოფას). რეალური ბარათები არ გამოიყენება |
| AI მოდელი | მომხმარებლის საკუთარი Claude claude.ai-ზე Custom Connector-ით (დამატებითი LLM judge არ გამოიყენება) |

## ტექნოლოგიები, AI მოდელები და პროტოკოლები

| კომპონენტი | ვერსია | დანიშნულება |
| --- | --- | --- |
| Claude (Anthropic) | claude.ai | სავაჭრო აგენტი (Tool Calling, Custom Connector) |
| UCP & AP2 | 2026-08-25 / v0.2 | მაღაზიის პროტოკოლი (კატალოგი, checkout, `/complete`, მიწოდება, ფასდაკლება, შეკვეთები) და გადახდის მანდატები |
| MCP & MCP Apps (`io.modelcontextprotocol/ui`) | 2026-01-26 | აგენტის კონექტორი და ჩატში ჩაშენებული შეთავაზების ბარათი |
| RFC 9421 / RFC 9530 / RFC 7638 | — | ორმხრივი HTTP ხელმოწერები, `Content-Digest`, JWK thumbprint-ები |
| .NET, ASP.NET Core, EF Core, Dapper | 10.0 | UCP Integrator API, Worker და Mock Shop (Clean Architecture) |
| PostgreSQL, Redis, RabbitMQ | — | UCP Integrator მონაცემთა ბაზა, ქეში, Outbox და Order Webhooks |
| React, TypeScript, Vite, Tailwind, TanStack | React 19 | UCP Integrator Admin UI (ქართული და ინგლისური) |
| PHP / WooCommerce Plugin | PHP 8.1+ | WooCommerce მაღაზიების თანმხლები პლაგინი |
| Python, `uv`, FastAPI, Uvicorn, MCP SDK, `httpx2`, `cryptography`, SQLite | 3.13 / 0.12 / 0.165 / 2.3 | `backend/ucp-connector/` MCP გეითვეი, AES-GCM Vault და UCP კლიენტი |
| Docker Compose, Caddy, OpenTelemetry, Grafana, k6 | Caddy 2.10 | ლოკალური და VPS დეპლოი, ავტომატური HTTPS, ლოგები/ტრეისები/მეტრიკები |

## დემოს გაშვება (Setup & Run)

### 1. UCP Integrator-ის გაშვება (მაღაზიის მხარე)

საჭიროა Docker.

```bash
docker compose up -d --build
```

1. გახსენით Admin UI მისამართზე `http://localhost:5173` და შედით ანგარიშით `admin@local.dev` / `Dev!Passw0rd`.
2. გახსენით **Connector**, დატოვეთ შაბლონი **Mock shop (Generic REST)** და შექმენით draft.
3. **Connection → Credentials**-ში დაამატეთ `mock-shop-api-key` მნიშვნელობით `mock-shop-dev-key`.
4. დააჭირეთ **Test all operations**, შემდეგ **Publish**. ჩართეთ **wallet** გადახდის handler.
5. UCP API ხელმისაწვდომი იქნება `http://localhost:8080`-ზე (`/.well-known/ucp`).

პორტების სრული სია, observability პროფილი, WooCommerce და კონტეინერების გარეშე გაშვება იხილეთ [docs/developer-guide.md](docs/developer-guide.md)-ში.

### 2. AI Connector-ის (`backend/ucp-connector/`) დაყენება და გაშვება

`backend/ucp-connector/` არის Python MCP გეითვეი, რომელსაც სჭირდება ინტეგრატორის მისამართი (`GATEWAY_MERCHANT_URL`) და საჯარო HTTPS მისამართი 443 პორტზე (claude.ai-სა და ინტეგრატორისთვის, რომელიც კითხულობს აგენტის `/.well-known/ucp` პროფილს).

#### ლოკალურად (`uv`)

```bash
cd backend/ucp-connector
cp .env.example .env
# .env-ში შეავსეთ:
# GATEWAY_PUBLIC_BASE_URL=https://<თქვენი-საჯარო-დომენი>
# GATEWAY_MERCHANT_URL=http://127.0.0.1:8080          # ან ინტეგრატორის საჯარო HTTPS URL
# GATEWAY_ENCRYPTION_KEY=<32 ბაიტი base64url — გენერაციის ბრძანება ფაილშია>
uv sync
uv run --env-file .env gateway                        # 127.0.0.1:8787
```

#### Docker Compose-ით (ერთ ჰოსტზე ავტომატური HTTPS-ით)

```bash
cd backend/ucp-connector
# შექმენით .env compose.yaml-ის გვერდით: PUBLIC_HOST, GATEWAY_ENCRYPTION_KEY, MERCHANT_URL
docker compose up -d --build
```

#### აგენტის დამტკიცება და Claude-თან დაკავშირება

1. **ინტეგრატორში აგენტის დამტკიცება:** UCP Integrator-ის Admin UI-ში (`http://localhost:5173`) დაამტკიცეთ AI Connector აგენტი (ჩნდება პირველი მოთხოვნის შემდეგ) და დარწმუნდით, რომ wallet გადახდის handler ჩართულია.
2. **მომხმარებლის რეგისტრაცია AI Connector-ში:** გახსენით პლატფორმა (`http://127.0.0.1:8787` ან თქვენი HTTPS დომენი), დარეგისტრირდით და დაამატეთ მისამართი და სენდბოქს ბარათები.
3. **კონექტორის URL:** Dashboard-ზე დააგენერირეთ კონექტორის URL (`https://<host>/mcp/<token>`).
4. **claude.ai-ში დამატება:** **Settings → Connectors → Add custom connector** და ჩასვით URL.
5. **დემოს გავლა:** ჩართეთ კონექტორი ჩატში და გაიარეთ [backend/ucp-connector/docs/demo/scenarios.md](backend/ucp-connector/docs/demo/scenarios.md). შეკვეთები და აგენტის ტრაფიკი აჩვენეთ UCP Integrator-ის Admin UI-ში.
6. **ტესტების შემოწმება:** `cd backend/ucp-connector && uv run pytest`.

AI Connector-ის გარემოს ცვლადები, Azure VM დეპლოი და უსაფრთხოების მოდელი იხილეთ [backend/ucp-connector/docs/deployment.md](backend/ucp-connector/docs/deployment.md) და [backend/ucp-connector/docs/security.md](backend/ucp-connector/docs/security.md)-ში.

## შეცდომის სცენარები (Error Scenarios)

| სიტუაცია | სისტემის რეაქცია |
| --- | --- |
| ინტეგრატორს აგენტი არ დაუმტკიცებია (`403`) | ინსტრუმენტები აბრუნებს `merchant_not_approved`-ს; დაამტკიცეთ ინტეგრატორის Admin UI-ში |
| მაღაზიის Rate Limit (`429`) | ავტომატური გამეორება `Retry-After`-ით (მაქს. 10 წმ, 3 მცდელობა) |
| გაყალბებული ან არარსებული RFC 9421 ხელმოწერა | ორივე მხარე უარყოფს მოთხოვნას/პასუხს; ინსტრუმენტი აბრუნებს `blocked`-ს |
| პროდუქტის ID, რომელიც ამ მომხმარებლის ძიებიდან არ მოსულა | იბლოკება `unknown_id`-ით |
| მაღაზია checkout-ს ვერ ამზადებს ან wallet ტოკენს არ იღებს | ვარიანტი იშლება (`not_ready`, `no_wallet_payment`) და მისი checkout უქმდება |
| Accept ბარათის ერთჯერადი ტოკენის გარეშე | იბლოკება `bad_accept_token`-ით |
| ფასი ან პროდუქტი შეიცვალა Accept-ამდე | არაფერი იხდება; ბარათი აჩვენებს ახალ ფასს და ხელახლა ითხოვს დასტურს |
| ბარათი უარყოფილია მაღაზიის/PSP-ის მიერ | `declined` მაღაზიის მიზეზით; შეთავაზება ღია რჩება |
| მაღაზია მომხმარებელს გადახდის გვერდზე გზავნის (Escalation / 3DS) | `requires_action` მაღაზიის `continue_url` ბმულით |
| ორჯერ Accept ან `/complete`-ის დაკარგული პასუხი | ერთი შეკვეთა: `idempotency_key` შესყიდვის ID-ია, ხელახალი `/complete` იმავე შეკვეთას აბრუნებს |
| შეკვეთის Webhook-ის მიწოდების ხარვეზი (UCP Integrator) | Worker-ი აგზავნის Outbox-იდან RabbitMQ-ის მეშვეობით retry-ით და polling fallback-ით |

## ტექნიკური კომპრომისები (Trade-offs)

- **მაღაზია რჩება სიმართლის წყაროდ (Source of Truth):** UCP Integrator არ აკოპირებს კატალოგს ან მარაგებს — ეს გამორიცხავს ფასების აცდენას, მაგრამ დაყოვნება დამოკიდებულია მაღაზიის API-ზე (რისთვისაც გამოიყენება Redis ქეში).
- **Accept ბარათი ეყრდნობა ჰოსტის იზოლაციას:** ვენდობით claude.ai-ს, რომ `visibility: ["app"]` ინსტრუმენტებსა და `_meta`-ს მოდელს არ აჩვენებს; MCP Apps-ის გარეშე კლიენტებისთვის fallback არის პლატფორმის შეთავაზების გვერდი ავტორიზაციითა და CSRF-ით.
- **მსჯელობა ფიქსირებული კითხვარის ნაცვლად:** Claude ცოცხალი კატალოგიდან წყვეტს, რა იკითხოს; ყველა ვარიანტს მომხმარებელი ბარათზე Accept-ამდე ხედავს.
- **Path-ტოკენი AI Connector-ში OAuth 2.1-ის ნაცვლად:** claude.ai-ს დღესვე უკავშირდება; გაჟონილი URL შეიძლება გაუქმდეს და თავიდან დაგენერირდეს Dashboard-ზე.
- **ერთი SQLite ფაილი `ucp-connector`-ში და სენდბოქს ტოკენები:** სწრაფია ლოკალური/ჰაკათონის დემოსთვის; რეალურ გარემოში საჭიროა PSP/ქსელის ტოკენები და AP2 მანდატები.

## მასშტაბირება (Scaling)

- **UCP Integrator (მაღაზიის მხარე):** თითოეული მაღაზია ეშვება იზოლირებულ single-tenant ინსტანციად (VPS/Docker/K8s) Postgres + Redis + RabbitMQ + Worker-ით; უკვე ჩაშენებულია OpenTelemetry მეტრიკები/ტრეისები და k6 დატვირთვის ტესტები (`perf/`).
- **AI Connector (მომხმარებლის მხარე):** SQLite-ის შეცვლა PostgreSQL-ით და რამდენიმე ინსტანცია Load Balancer-ის უკან stateless MCP რეჟიმში.
- **გასაღებების მართვა:** RFC 9421 ხელმოწერის გასაღებები KMS/HSM-ში და როტაცია `keys[]`-ით (უცნობ `kid`-ზე ინტეგრატორი პროფილს თავიდან კითხულობს).
- **მეტი მაღაზია და რეალური გადახდები:** ნებისმიერი UCP მაღაზიის დინამიური დაკავშირება, OAuth 2.1 კონექტორისთვის და რეალური ქართული PSP (TBC/BOG) ტოკენები და AP2 მანდატები.

## დამატებითი დოკუმენტაცია

- **UCP Integrator:** [დეველოპერის გზამკვლევი (პორტები, ანგარიშები, დეპლოი)](docs/developer-guide.md) · [გეგმა](docs/PLAN.md) · [ADR-ები](docs/adr/) · [მაღაზიის მეპინგი](docs/connectors/MAPPING.md) · [Onboarding](docs/runbooks/merchant-onboarding.md) · [VPS Runbook](docs/runbooks/deploy-vps.md) · [Threat Model](docs/security/threat-model.md) · [ქართული ელ-კომერციის კვლევა](docs/research/georgia-ecommerce-market/REPORT.md)
- **AI Connector (`backend/ucp-connector/`):** [AI Connector README](backend/ucp-connector/README.md) · [უსაფრთხოების მოდელი და MCP ინსტრუმენტები](backend/ucp-connector/docs/security.md) · [დეპლოი და კონფიგურაცია](backend/ucp-connector/docs/deployment.md) · [დემო სცენარები](backend/ucp-connector/docs/demo/scenarios.md)
- **დემო და ენები:** [დემო ვიდეო (2 წთ)](docs/demo-video/README.md) · [English README](README.en.md)
