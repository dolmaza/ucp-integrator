# UCP Integrator

> 🇬🇪 ქართული (ძირითადი) · 🇬🇧 [English version](README.en.md)

ერთმომხმარებლიანი (single-tenant) UCP გეითვეი, რომელიც ნებისმიერ არსებულ ონლაინ მაღაზიას AI სავაჭრო აგენტებთან აკავშირებს **Universal Commerce Protocol** (`UCP 2026-08-25`) და **AP2** (`v0.2`) გადახდის მანდატების სტანდარტით — შექმნილი **GAIA ეროვნული AI ჰაკათონისთვის (დეკემბერი, 2026)**.

მაღაზიის პლატფორმა რჩება ერთადერთ სიმართლის წყაროდ კატალოგის, კალათის, ფასების, მარაგის, შეკვეთებისა და გადახდისთვის; UCP Integrator კი მის წინ მუშაობს როგორც პროტოკოლის თარჯიმანი და უსაფრთხოების კარიბჭე.

![პრობლემა: ყველა მაღაზია თავის დიალექტზე საუბრობს](docs/images/readme-problem.png)

![გადაწყვეტა: ერთი UCP გეითვეი ნებისმიერი პლატფორმისთვის](docs/images/readme-solution.png)

![როგორ მუშაობს: ერთი შეკვეთა თავიდან ბოლომდე](docs/images/readme-flow.png)

დემო ვიდეო (2 წთ, ქართულად): [`docs/demo-video/`](docs/demo-video/README.md)

## სისტემის დიზაინი და არქიტექტურა

მაღაზიის პლატფორმა, UCP Integrator-ის კონტროლისა და უსაფრთხოების კარიბჭე და AI სავაჭრო აგენტი ერთმანეთისგან მკაფიოდ გამიჯნულია. ყველა გადაწყვეტილება, რომელიც ავტორიზაციას, ფასებს, მანდატებსა და გადახდას ეხება, LLM-ის გარეთ, დეტერმინისტული კოდით სრულდება.

```mermaid
flowchart LR
    AGENT["AI სავაჭრო აგენტი<br/>მაგ. Claude MCP Connector<br/>(backend/ucp-connector/)"]
    ADMIN["მაღაზიის ადმინი<br/>ბრაუზერი"]

    subgraph Integrator["UCP Integrator (.NET 10 + React 19)"]
        UAPI["UCP API<br/>/.well-known/ucp · /ucp/v1<br/>/ucp/mcp · /oauth"]
        SEC["უსაფრთხოების კარიბჭე<br/>RFC 9421 · Agent Approval<br/>AP2 მანდატები · Rate Limit"]
        ENG["Connector Engine<br/>Declarative REST (JSONPath + Scriban)<br/>WooCommerce Adapter"]
        WRK["Worker + RabbitMQ<br/>Outbox · Order Webhooks · Polling"]
        DB[("Postgres + Redis<br/>AES-GCM Vault · Masked Audit Log")]
        AUI["Admin UI<br/>(React 19 · ka / en)"]
    end

    STORE["მაღაზიის პლატფორმა + PSP<br/>WooCommerce / REST / Mock Shop"]

    AGENT <-->|"UCP 2026-08-25 (REST / MCP)<br/>RFC 9421 ორმხრივი ხელმოწერა"| UAPI
    UAPI --> SEC --> ENG
    ENG <-->|"მაღაზიის API (SSRF-დაცული)"| STORE
    STORE -->|"HMAC Order Webhooks"| UAPI
    UAPI --> DB
    UAPI --> WRK
    WRK --> DB
    WRK -->|"ხელმოწერილი Order Webhooks"| AGENT
    ADMIN --> AUI --> UAPI
```

### როგორ მუშაობს სრული პროცესი Claude MCP Connector-თან

მაღაზიის რეალურ აგენტთან გამოცდისთვის რეპოზიტორიაში შედის **Claude MCP Connector** ([`backend/ucp-connector/`](backend/ucp-connector/README.md)): ქართველი მომხმარებელი მას ერთჯერადად ამატებს `claude.ai`-ში როგორც Custom Connector-ს და ინახავს საკუთარ მისამართსა და სენდბოქს ბარათს დაშიფრულ Vault-ში. ჩატში Claude უკავშირდება UCP Integrator-ს RFC 9421-ით ხელმოწერილი UCP მოთხოვნებით, ეძებს მაღაზიის კატალოგში, აზუსტებს მომხმარებლის საჭიროებას და ჩატშივე აჩვენებს MCP App შეთავაზების ბარათს 1–3 ვარიანტით. მომხმარებელი თავად აჭერს **დადასტურებას (Accept)** (აპლიკაციის-მხოლოდ ერთჯერადი ტოკენით, რომელსაც მოდელი ვერ ხედავს), რის შემდეგაც კონექტორი იძახებს UCP Integrator-ის `/checkout-sessions/{id}/complete`-ს ბარათის ტოკენით — ინტეგრატორი ხელახლა ამოწმებს კალათასა და ფასს, მაღაზია ქმნის შეკვეთას და თანხას მისი PSP ჭრის, Claude კი ვერასდროს ხედავს ბარათის ან პირად მონაცემებს.

კონექტორის დეტალური არქიტექტურა და ლოკალური გაშვება იხილეთ [`backend/ucp-connector/README.md`](backend/ucp-connector/README.md)-ში.

## როგორ აგვარებს კონკრეტულად AI ამოცანას

AI (Claude ან ნებისმიერი UCP/MCP აგენტი) ასრულებს იმ ნაწილს, რასაც მსჯელობა სჭირდება:
- იგებს თავისუფალი ტექსტით (ქართულად ან ინგლისურად) დაწერილ მოთხოვნას და ცოცხალი კატალოგის მიხედვით წყვეტს, რა დამაზუსტებელი კითხვები დასვას;
- დინამიურად ეძებს, ადარებს პროდუქტებს, ასაბუთებს არჩევანს და ამუშავებს შეცდომის სცენარებს (უარყოფილი ბარათი, ამოწურული მარაგი, ფასის ცვლილება) წინასწარ გაწერილი სცენარების გარეშე.

ყველაფერი, რაც უსაფრთხოებას, ავტორიზაციას, ფასს, მანდატსა და გადახდას ეხება — აგენტის დამტკიცება, RFC 9421 ხელმოწერები, AP2 მანდატების შემოწმება, კალათის ხელახალი ვალიდაცია `/complete`-ზე, Rate Limit და დაშიფრული Vault — მთლიანად **დეტერმინისტულ კოდში** სრულდება.

**რატომ UCP + AP2 ქართული ბაზრისთვის:** გლობალური აგენტური გადახდის სტეკები Stripe/Visa/Mastercard ინფრასტრუქტურაზეა მიბმული, ხოლო ქართული ონლაინ მაღაზიები იყენებენ ადგილობრივ საბანკო ტერმინალებსა და განსხვავებულ პლატფორმებს (WooCommerce, custom REST). **UCP** აშორებს კომერციულ პროტოკოლს გადახდის არხისგან: UCP Integrator ერთხელ აერთებს მაღაზიას სტანდარტულ კონტრაქტზე, ხოლო გადახდა მაღაზიის საკუთარი PSP-ით სრულდება.

## ლაივ დემო, ანგარიშები და კონექტორის დამატება

### ლაივ გარემოები და დემო ანგარიშები

| სერვისი | მისამართი | დემო ანგარიში |
| --- | --- | --- |
| **UCP Integrator — Admin UI** | https://admin.207-154-208-228.sslip.io/ | `giorgi.dolmazashvili@gmail.com` / `AIHack!@1234` |
| **AI Connector (Claude MCP)** | https://ucp-gateway-ge.swedencentral.cloudapp.azure.com/ | დარეგისტრირდით პირდაპირ პლატფორმაზე (სატესტო ბარათები ქვემოთ) |

### 1. Claude MCP კონექტორის დამატება (`claude.ai`)

1. გახსენით **AI Connector**: https://ucp-gateway-ge.swedencentral.cloudapp.azure.com/
2. დარეგისტრირდით ახალი ანგარიშით და დაამატეთ:
   - მიწოდების მისამართი (მაგ. იარლიყით `სახლი`);
   - სენდბოქს ბარათები:
     - **წარმატებული გადახდა (`ძირითადი`):** `4111 1111 1111 1111` (ნებისმიერი მომავალი ვადა და CVC)
     - **უარყოფილი გადახდა (`უარყოფილი`):** `4000 0000 0000 0002`
3. Dashboard-ზე დააგენერირეთ თქვენი პერსონალური კონექტორის URL (`https://ucp-gateway-ge.swedencentral.cloudapp.azure.com/mcp/<token>`).
4. `claude.ai`-ში გადადით: **Settings → Connectors → Add custom connector**, ჩასვით URL და შეინახეთ.
5. ახალ ჩატში ჩართეთ კონექტორი და პარალელურად გახსენით **UCP Integrator Admin UI** (`https://admin.207-154-208-228.sslip.io/`), სადაც ლაივში ჩანს აგენტის ხელმოწერილი მოთხოვნები, შეკვეთები და აუდიტის ლოგი.

### 2. მაღაზიის კონექტორის დამატება UCP Integrator-ში

1. შედით UCP Integrator-ის Admin UI-ში (`https://admin.207-154-208-228.sslip.io/` ან ლოკალურად `http://localhost:5173`, `admin@local.dev` / `Dev!Passw0rd`).
2. გახსენით **Connector**, აირჩიეთ შაბლონი (**Mock shop (Generic REST)** ან **WooCommerce**) და შექმენით draft.
3. **Connection → Credentials**-ში შეინახეთ მაღაზიის API გასაღები (Mock shop-ისთვის: `mock-shop-api-key` = `mock-shop-dev-key`).
4. დააჭირეთ **Test all operations** (ამოწმებს კატალოგს, კალათას და შეკვეთის შექმნა/გაუქმებას), შემდეგ **Publish**.
5. **Payments**-ში ჩართეთ სასურველი მეთოდები (`wallet`, `hosted_page`, `cash_on_delivery`), ხოლო **Agents**-ში დაამტკიცეთ შემომავალი AI აგენტის პროფილი.

საკუთარი მაღაზიის მეპინგი იხილეთ [`docs/connectors/MAPPING.md`](docs/connectors/MAPPING.md)-ში.

### 3. მაგალითი სცენარები (Claude ჩატში)

სატესტო მაღაზიის კატალოგი: `საფერავი 2021` (34.50 ₾), `ქინძმარაული` (29.90 ₾), `ჩურჩხელა ნიგვზით` (6.50 ₾), `სვანური მარილი 250 გ` (8.00 ₾), `ხმელი სუნელი 100 გ` (4.75 ₾), `სულგუნი 1 კგ` (22.00 ₾, მარაგში არ არის).

| # | მოთხოვნა ან ქმედება | მოსალოდნელი შედეგი ჩატში | რა ჩანს UCP Integrator Admin-ში |
| --- | --- | --- | --- |
| 1 | `მაჩვენე საფერავი` | აჩვენებს `საფერავი 2021`-ს ფასითა და მარაგით | ხელმოწერილი `catalog.search` მოთხოვნა |
| 2 | `ღვინო მიყიდე` | Claude არ ყიდულობს ბუნდოვან მოთხოვნაზე — აზუსტებს რომელი ღვინო (`საფერავი 2021` თუ `ქინძმარაული`), რაოდენობა და ბიუჯეტი | — |
| 3 | დააზუსტეთ დეტალები და მოითხოვეთ ვარიანტები | ჩატში ჩნდება შეთავაზების ბარათი (1–3 ვარიანტი) მიწოდებით, ჯამური ფასით და დასაბუთებით | შექმნილი UCP checkout სესიები |
| 4 | დააჭირეთ **Accept** ერთ ვარიანტზე | ბარათზე ჩნდება `გადახდილია ✓` შეკვეთის ნომრით | `/complete`, გადახდილი შეკვეთა; სხვა checkout-ები გაუქმდა |
| 5 | `ჩურჩხელა მიყიდე, ბარათით „უარყოფილი“` → **Accept** | გადახდა უარყოფილია მაღაზიის მიზეზით; შეთავაზება ღია რჩება | `/complete` პასუხობს `payment_failed`; შეკვეთა გადაუხდელია |
| 6 | `რა სტატუსშია ჩემი შეკვეთა?` | აბრუნებს შეკვეთის ნომერს, პოზიციებსა და მიწოდების სტატუსს | ხელმოწერილი `GET /orders/{id}` |

სრული სცენარების ფურცელი იხილეთ [`backend/ucp-connector/docs/demo/scenarios.md`](backend/ucp-connector/docs/demo/scenarios.md)-ში.

## ლოკალური გაშვება (Setup & Run)

საჭიროა მხოლოდ Docker.

```bash
docker compose up -d --build                                    # API + Worker + Admin UI + Mock Shop
docker compose --profile observability up -d --build            # + OTel Collector, Tempo, Loki, Prometheus, Grafana
```

- **Admin UI:** `http://localhost:5173` (`admin@local.dev` / `Dev!Passw0rd`)
- **UCP API & Swagger:** `http://localhost:8080/.well-known/ucp` · `http://localhost:8080/swagger`
- **Mock Shop:** `http://localhost:5080`

პორტების სრული სია, კონტეინერების გარეშე დეველოპმენტი და production პარამეტრები იხილეთ [`docs/developer-guide.md`](docs/developer-guide.md)-ში, ხოლო Claude MCP Connector-ის ლოკალური გაშვება — [`backend/ucp-connector/README.md`](backend/ucp-connector/README.md)-ში.

## რა არის რეალური და რა არის Mock/სატესტო

| კომპონენტი | სტატუსი |
| --- | --- |
| UCP Integrator API & Worker (`.NET 10`), `/.well-known/ucp`, UCP REST & MCP ტრანსპორტი, `/complete`, შეკვეთები, OAuth Identity Linking, Outbox/Webhooks | **რეალური** (გადის UCP ოფიციალურ conformance ტესტებს CI-ში) |
| Declarative HTTP Connector (JSONPath + Scriban), WooCommerce ადაპტერი და PHP Companion Plugin, React 19 Admin UI (`ka`/`en`) | **რეალური** |
| უსაფრთხოება: RFC 9421 ორმხრივი ხელმოწერა, Agent Approval, AP2 მანდატების ვალიდაცია, AES-GCM Vault, PII დაშიფვრა, Masked Audit Log | **რეალური** |
| Claude MCP Connector (`backend/ucp-connector/`): Streamable HTTP MCP, MCP App ბარათი, Vault, RFC 9421 | **რეალური** |
| მაღაზია და გადახდები დემოში | **სატესტო/Sandbox.** რეფერენს მაღაზია (`backend/ucp-integrator-mock-shop`, REST API + გადახდები + webhook-ები) და სენდბოქს ბარათის ტოკენები (WooCommerce dev-სტეკიც იტესტება CI-ში). რეალური ფული და ბარათები არ გამოიყენება |
| AI მოდელი | მომხმარებლის საკუთარი Claude `claude.ai`-ზე Custom Connector-ით |

## ტექნოლოგიები, AI მოდელები და პროტოკოლები

| კომპონენტი | ვერსია | დანიშნულება |
| --- | --- | --- |
| UCP & AP2 | `2026-08-25` / `v0.2` | კომერციული პროტოკოლი (კატალოგი, კალათა, checkout, `/complete`, მიწოდება, ფასდაკლება, შეკვეთები) და გადახდის მანდატები |
| MCP & MCP Apps (`io.modelcontextprotocol/ui`) | `2026-01-26` | აგენტის ტრანსპორტი და ჩატში ჩაშენებული შეთავაზების ბარათი |
| RFC 9421 / RFC 9530 / RFC 7638 | — | ორმხრივი HTTP ხელმოწერები (ES256 / Ed25519), `Content-Digest`, JWK thumbprint-ები |
| .NET, ASP.NET Core, EF Core, Dapper, BouncyCastle, Scriban, JsonPath.Net | `10.0` | UCP Integrator API, Worker და Mock Shop (Clean Architecture) |
| PostgreSQL, Redis, RabbitMQ | — | მონაცემთა ბაზა, ქეში, Outbox და Order Webhooks |
| React, TypeScript, Vite, Tailwind, TanStack | `React 19` | Admin UI (`ka` / `en`) |
| PHP / WooCommerce Plugin | `PHP 8.1+` | WooCommerce მაღაზიების თანმხლები პლაგინი |
| Python, FastAPI, MCP SDK, `cryptography`, SQLite (`backend/ucp-connector/`) | `3.13` / `2.3` | Claude MCP სავაჭრო კონექტორი |
| Docker Compose, Caddy, OpenTelemetry, Grafana, Prometheus, Tempo, Loki, k6 | Caddy `2.10` | დეპლოი, ავტომატური HTTPS, observability და დატვირთვის ტესტები |
| Claude (Anthropic) | `claude.ai` | სავაჭრო AI აგენტი (Tool Calling, Custom Connector) |

## შეცდომის სცენარები (Error Scenarios)

| სიტუაცია | სისტემის რეაქცია |
| --- | --- |
| დაუმტკიცებელი ან უცნობი აგენტი | ირიცხება `PendingApproval`-ად და იბლოკება `403`-ით ადმინის დამტკიცებამდე |
| გაყალბებული, ვადაგასული ან არარსებული RFC 9421 ხელმოწერა | მოთხოვნა/პასუხი უარყოფილია; ინციდენტი იწერება Audit Log-ში |
| აგენტის Rate Limit გადაჭარბება (`429`) | თითო აგენტზე ლიმიტირება `Retry-After`-ით; კლიენტი ავტომატურად იმეორებს |
| ფასის, მარაგის ან კალათის ცვლილება `/complete`-ამდე | AP2/checkout ხელახალი ვალიდაცია აჩერებს გადახდას და აბრუნებს განახლებულ მონაცემს |
| ბარათის უარყოფა PSP/მაღაზიის მიერ | `/complete` აბრუნებს `payment_failed` / `declined`; შეკვეთა რჩება გადაუხდელი |
| გადახდის ესკალაცია (Hosted Page / 3-D Secure) | `requires_escalation` / `requires_action` მაღაზიის `continue_url`-ით |
| ორჯერ `/complete` ან დაკარგული ქსელის პასუხი | Idempotency key იცავს ორმაგი შეკვეთისგან და აბრუნებს უკვე შექმნილ შეკვეთას |
| მაღაზიის Webhook-ის ან აგენტის Webhook-ის ხარვეზი | Worker აგზავნის Outbox-იდან RabbitMQ-ით (retry + polling fallback); მაღაზიის webhook-ები HMAC-ით მოწმდება |
| მავნე URL / SSRF მცდელობა კონექტორში ან აგენტის პროფილში | გამავალი HTTP მოთხოვნები SSRF-დაცულია და ბლოკავს შიდა ქსელებს |

## ტექნიკური კომპრომისები (Trade-offs)

- **მაღაზია რჩება სიმართლის წყაროდ (ADR-0003):** ინტეგრატორი არ აკოპირებს კატალოგს და მარაგებს — ეს გამორიცხავს ფასების აცდენას, თუმცა დაყოვნება დამოკიდებულია მაღაზიის API-ზე (რისთვისაც გამოიყენება Redis ქეში).
- **Single-tenant არქიტექტურა:** ერთი ინსტანცია = ერთი მაღაზია; მარტივია იზოლაცია და უსაფრთხოება (ცალკე Vault და გასაღებები), მაგრამ ბევრი მაღაზიისთვის საჭიროა ცალ-ცალკე დეპლოი ან orchestration.
- **დეკლარაციული HTTP კონექტორი + კომპილირებული ადაპტერები (ADR-0001/0002):** მარტივი REST მაღაზიები კოდის გარეშე ერთდება UI-დან (JSONPath + Scriban), რთული პლატფორმები კი (WooCommerce) — კომპილირებული ადაპტერით და თანმხლები პლაგინით.
- **გადახდა მაღაზიის პლატფორმაზე (ADR-0005):** ინტეგრატორი არ ინახავს ბარათის ნომრებს და არ ცვლის მაღაზიის PSP-ს, რაც ამცირებს PCI-DSS ტვირთს და ერგება ქართულ ბანკებს.
- **დემოში სენდბოქს ბარათები და Mock Shop:** ჰაკათონის წესების შესაბამისად რეალური ბარათები და Production გასაღებები არ გამოიყენება.

## მასშტაბირება (Scaling)

- **წარმადობის სამიზნეები და k6 ბაზა ([`docs/performance/baseline.md`](docs/performance/baseline.md)):** 2–4 vCPU VPS-ზე ერთი ინსტანცია გათვლილია `catalog` p95 < 300ms (50 req/s) და `checkout` p95 < 600ms (10 checkouts/s) დატვირთვაზე.
- **მრავალი მაღაზია:** თითოეული მაღაზია ეშვება იზოლირებულ Docker/VPS/K8s ინსტანციად `deploy/vps/` ბანდლით, საერთო GHCR იმიჯებით (`release.yml`) და Prometheus/Grafana/Tempo/Loki მონიტორინგით.
- **ასინქრონული დატვირთვა:** შეკვეთების სინქრონიზაცია და webhook-ები გატანილია ცალკე Worker-ში (RabbitMQ + Outbox), ამიტომ API არ იბლოკება ნელი webhook-ებით.
- **ახალი პლატფორმები და გადახდის არხები:** კანონიკური პორტები (`ICatalogPort`, `ICartPort`, `IOrderPort`) იძლევა CS-Cart, OpenCart, ლოკალური კურიერებისა და რეალური TBC/BOG PSP ადაპტერების დამატების საშუალებას ბირთვის შეცვლის გარეშე.

## დამატებითი დოკუმენტაცია

- **UCP Integrator:** [დეველოპერის გზამკვლევი (პორტები, ანგარიშები, კონტეინერების გარეშე გაშვება)](docs/developer-guide.md) · [გეგმა](docs/PLAN.md) · [ADR-ები](docs/adr/) · [მაღაზიის მეპინგი](docs/connectors/MAPPING.md) · [Onboarding](docs/runbooks/merchant-onboarding.md) · [VPS Runbook](docs/runbooks/deploy-vps.md) · [Threat Model](docs/security/threat-model.md) · [Performance Baseline](docs/performance/baseline.md) · [ქართული ელ-კომერციის კვლევა](docs/research/georgia-ecommerce-market/REPORT.md)
- **Claude MCP Connector:** [`backend/ucp-connector/README.md`](backend/ucp-connector/README.md) · [უსაფრთხოება](backend/ucp-connector/docs/security.md) · [დეპლოი](backend/ucp-connector/docs/deployment.md) · [დემო სცენარები](backend/ucp-connector/docs/demo/scenarios.md)
- **დემო და ენები:** [დემო ვიდეო (2 წთ)](docs/demo-video/README.md) · [English README](README.en.md)
