# Georgian E-commerce Platform Landscape and the UCP Integration Opportunity

Research date: 6 December 2026. Market: Georgia (country). Prepared as input for a business pitch.

**How to read the labels**

| Label | Meaning |
|---|---|
| **[V]** | Verified: read directly in a primary or reputable source (linked in section 12) |
| **[S]** | Secondary: reported by a source I could not open directly (search-result extract or a press summary) |
| **[M]** | Own measurement, taken for this report on 6 Dec 2026 (method in Appendix A) |
| **[E]** | Estimate: derived by calculation from [V]/[S] figures; the calculation is shown |
| **[A]** | Assumption: not supported by data; needs validation |

---

## 1. Executive summary

- **The market is real and growing fast.** Georgian e-commerce reached GEL 3.5bn in 2024 and is forecast at GEL 4.7bn for 2025 and GEL 10.7bn by 2030 (20.5% CAGR). [V] But only GEL 0.5bn of the 2024 figure is local retail (goods sold by Georgian merchants), which is the part a UCP integration serves. [V]
- **About 10,000 Georgian companies sell online**, 4.0% of all companies versus 20.6% in the EU. [V] About 69% of them (roughly 6,900) sell through their own website, alone or alongside marketplaces. [E]
- **Between 2,800 and 4,200 Georgian online stores are detectable by technology trackers.** [V/S] WooCommerce runs 50–79% of them, roughly **2,000 stores**, a figure three independent trackers converge on. [E]
- **The stack is overwhelmingly PHP** (about 91% of detected stores). [E] SaaS is marginal (4–14%), and .NET and Java appear almost only in custom builds.
- **The largest retailers do not use off-the-shelf platforms.** In a sample of 75 prominent Georgian shop sites, about 60% run custom builds (mostly Next.js, Nuxt, Angular or React front ends over private APIs) and only 16% run a recognisable commerce platform. [M] Store count sits in WooCommerce; sales value sits in custom builds.
- **What we can support:** the existing WooCommerce connector covers about 2,000 stores today. Adding the CS-Cart and OpenCart connectors already on the roadmap takes that to roughly 2,300–2,500, about 85% of detectable storefronts. [E] The Generic REST connector is the route to the high-value custom retailers, one integration project at a time.
- **The main risk is demand timing, not technology.** Google's UCP checkout is live only for the US, Canada and Australia. [S] No source shows agent-driven checkout available to Georgian shoppers yet. Merchants have no pain today; the pitch is a readiness and first-mover case.
- **Recommendation: VALIDATE FIRST.** Opportunity score 5.2 / 10 for Georgia alone (section 10). The numbers support a credible beachhead, not a large standalone market. The pitch is stronger if Georgia is framed as the launch market for a PHP-platform connector set that is reusable across the region.

---

## 2. Market size

### 2.1 Galt & Taggart (Bank of Georgia group), December 2025

All figures [V], read from the report text.

| Metric | 2024 | 1H 2025 | 2025 forecast | 2030 forecast |
|---|---:|---:|---:|---:|
| Total e-commerce | GEL 3.5bn | GEL 2.1bn (+40.6% y/y) | GEL 4.7bn | GEL 10.7bn |
| Local services (food delivery, taxi, parcels, tickets) | GEL 1.6bn | GEL 0.9bn | | about GEL 4.0bn |
| **Local retail (goods)** | **GEL 0.5bn** | **GEL 0.3bn** | | **about GEL 2.1bn** |
| Cross-border (Temu, Amazon, etc.) | GEL 1.4bn | GEL 0.9bn (+56.7% y/y) | GEL 1.8bn | GEL 4.7bn |

- Growth: tenfold from GEL 0.3bn in 2018. Local share rose from 16% (2018) to 61% (2024).
- Online share of retail turnover: 8.0% in 1H25 (2.2% local, 5.8% cross-border), against an EU average of 13.1%.
- Online shoppers: about 1.0 million; 37.4% of the population aged 15+ bought online in the past 12 months (2025), up 6.1 points in a year. Urban 43.4%, rural 26.1%. Ages 15–29: 61.1%.
- Enablers: 92% internet penetration (2025), 64% debit-card ownership (2024).
- Local retail e-commerce by category (2024): electronics 34%, FMCG 24%, cosmetics and pharma 21%, fashion 9%, home 8%.
- Excluded from these figures: travel, digital goods, gambling, financial services, and **social commerce** (Facebook, Instagram, TikTok sales), which the report says cannot be reliably quantified.

### 2.2 TBC Capital, December 2025

- 9M 2025 market: GEL 7.62bn, +35% y/y; domestic GEL 3.1bn, cross-border GEL 4.5bn. [S, via Commersant]
- About 5% of Georgian companies use e-commerce sales, more than half through their own platforms. [S; the PDF is image-based and could not be read directly]

**The two reports are not comparable.** TBC's nine-month total exceeds Galt & Taggart's full-year forecast, so TBC uses a wider definition. For a pitch, use Galt & Taggart: its methodology is published and its exclusions are explicit. Do not mix the two series on one slide.

### 2.3 The number that matters for us

UCP integration serves Georgian merchants selling goods through their own storefront. That is the **local retail** line: GEL 0.5bn in 2024, on track for roughly GEL 0.6–0.7bn in 2025 [E, from 1H25 of GEL 0.3bn growing 49% y/y], forecast about GEL 2.1bn by 2030. [V]

---

## 3. How many businesses sell online

| Fact | Figure | Label |
|---|---:|---|
| Companies selling products online | about 10,000 | [V] G&T, 2024 data |
| Share of all companies selling online | 4.0% (EU: 20.6%) | [V] G&T citing Geostat |
| Large companies selling online | 26.6% (EU: 31.4%) | [V] |
| Sell only through own website | 42.2% | [V] |
| Sell only through third-party platforms | 30.6% | [V] |
| Sell through both | 27.2% | [V] |
| Value split, own websites vs third-party platforms | roughly 30 / 70 | [V] |
| Enterprises with a website | 15.3% in 2025 (13.9% in 2024) | [S] BTU citing Geostat |
| Of those, offering online ordering or booking | 38.3% | [S] |
| Active business entities | about 255,500 | [S] Geostat business register |

**Derived:** companies with their own online sales channel = 10,000 × (42.2% + 27.2%) ≈ **6,900**. [E]

This is an upper bound for our purposes. It includes restaurants taking orders, service bookings, and sites with a simple order form rather than a cart. The technology trackers in section 4 find 2,800–4,200 actual storefronts, which is the more defensible base.

**Not counted anywhere:** informal sellers on Facebook and Instagram. Galt & Taggart lists the "informal market via social media" as a challenge and excludes it from market size. These sellers have no storefront to integrate, so they are outside our addressable market regardless of how many there are.

---

## 4. Platform distribution

### 4.1 What the trackers report

Four independent technology trackers cover Georgia. They disagree on totals because they crawl different domain sets and attribute sites to countries differently.

| Source | Stores tracked | WooCommerce | CS-Cart | OpenCart | Shopify | Label |
|---|---:|---:|---:|---:|---:|---|
| Aguko (.ge domains, 6 Dec 2026) | 2,841 | 78.85% | 3.77% | 2.99% | 2.50% | [V] |
| WMTips (2026) | 2,757 | 60.2% | 9% | 7% | 6.6% | [S] |
| AfterShip (2025/26) | 4,210 | 50.14% (2,110) | n/a | 3.57% (150) | 572 stores | [S] |
| Store Leads | n/a | about 2,040 | n/a | n/a | n/a | [S] |

Store Leads reports 2,071 Georgian e-commerce stores running WordPress, 98.5% of them on WooCommerce.

BuiltWith, WMTips and AfterShip blocked direct access, so their figures come from search-result extracts and should be re-checked in a browser before they go on a slide. Aguko was read in full.

### 4.2 Estimated store counts by platform

Counts are [E]: share × tracked total for each source, shown as a range.

| Platform | Type | Stack | Estimated stores | Basis |
|---|---|---|---:|---|
| **WooCommerce** | Open source | PHP / WordPress | **1,700 – 2,250** | WMTips 1,660; Store Leads 2,040; AfterShip 2,110; Aguko 2,240 |
| CS-Cart | Licensed, self-hosted | PHP | 105 – 250 | Aguko 107; WMTips 248 |
| OpenCart | Open source | PHP | 85 – 195 | Aguko 85; AfterShip 150; WMTips 193 |
| Shopify | SaaS | Hosted (Ruby) | 70 – 570 | Aguko 71; WMTips 182; AfterShip 572 |
| 1C-Bitrix | Licensed | PHP | about 90 | Aguko 3.17% |
| PrestaShop | Open source | PHP | about 65 | Aguko 2.22% |
| Squarespace, Ecwid, Webflow | SaaS | Hosted | about 40 combined | Aguko 1.34% |
| nopCommerce | Open source | .NET | about 17 | Aguko 0.60% |
| Magento / Adobe Commerce | Open source / enterprise | PHP | about 8 | Aguko 0.28% |
| SAP Commerce Cloud | Enterprise | Java | 1 | Aguko 0.04% |
| Komero, Sellit (local SaaS) | SaaS | Not disclosed | Unknown | Komero claims "hundreds of businesses"; no published count |
| Custom-built | Custom | Mixed | Unknown; see 4.3 | Largely invisible to trackers |

The wide Shopify range probably reflects scope: Aguko counts only .ge domains, while AfterShip likely includes Georgia-based stores on .com domains selling abroad. [A]

### 4.3 The large retailers are custom-built

Trackers detect platforms by signature, so they undercount custom builds. To check, I fingerprinted the home pages of prominent Georgian shop sites (Appendix A). Of 75 that responded:

| Category | Sites | Share | Examples |
|---|---:|---:|---|
| Custom JavaScript front end over a private API | 29 | 39% | veli.store, zoommer.ge, alta.ge, ee.ge, mymarket.ge, gpc.ge, pharmadepot.ge, 2nabiji.ge (Next.js); ispace.ge, biblusi.ge, pepela.ge (Nuxt); extra.ge (Angular) |
| Custom server-rendered | 16 | 21% | megatechnica.ge, megasport.ge, libre.ge (Laravel); jysk.ge, europroduct.ge, allmarket.ge, kant.ge (ASP.NET); spar.ge, nikora.ge (PHP) |
| Off-the-shelf commerce platform | 12 | 16% | pcshop.ge, sportmaster.ge, sulakauri.ge (WooCommerce); domino.com.ge, 8000vintages.ge (CS-Cart); dressup.ge (PrestaShop); ultra.ge (OpenCart); kontakt.ge (Magento); nova.ge (nopCommerce) |
| WordPress, no cart detected | 3 | 4% | |
| Not identified | 15 | 20% | |

All [M]. This is a convenience sample skewed to large brands, classified by automated signature matching and not checked by hand. Treat it as directional. For sites with a JavaScript front end the back-end language cannot be seen from outside.

It matches Galt & Taggart's own naming of market leaders: Veli.store and Extra.ge among marketplaces; Zoommer, Alta, Elit Electronics, PCShop and iSpace in electronics. [V] Of those seven, six are custom builds and one (PCShop) is WooCommerce. [M]

**Implication for the pitch:** quote WooCommerce for merchant count and custom builds for sales value. A claim that "WooCommerce support covers most of Georgian e-commerce" is true by number of stores and false by GEL.

---

## 5. Technology stack breakdown

Share of tracker-detected .ge stores, from Aguko's shares. [E]

| Stack | Share | Platforms |
|---|---:|---|
| PHP | about 91% | WooCommerce 78.85, CS-Cart 3.77, 1C-Bitrix 3.17, OpenCart 2.99, PrestaShop 2.22, Magento 0.28, others |
| Hosted SaaS | about 4% (up to about 14% on AfterShip's Shopify count) | Shopify, Squarespace, Ecwid, Webflow |
| .NET | under 1% | nopCommerce 0.60 |
| Java | under 0.1% | SAP Commerce Cloud |
| Unclassified "cart functionality" | about 3% | Generic cart signatures; likely custom |

Among custom builds in the 75-site sample [M]: JavaScript front ends dominate (Next.js 15, Nuxt 6, React 6, Angular 2). Where the server side is visible, Laravel/PHP appears on 12 sites and ASP.NET on 4. No Java back end was detected. Node.js is visible on one (extra.ge, Express).

**By platform type** [E]: open source about 85% of detected stores; licensed self-hosted (CS-Cart, Bitrix) about 7%; SaaS 4–14%; enterprise suites well under 1%. Enterprise-scale merchants in Georgia build rather than buy.

---

## 6. How UCP gets solved today

- **Shopify merchants** are UCP-enabled by the platform; Shopify turned on agentic storefronts by default in March 2026. [S] These 70–570 Georgian stores do not need us.
- **WooCommerce merchants** have no first-party UCP support in core as of August 2026. [S] Third-party plugins exist (UCPhub, WebToffee, SiteUpgradePro), described as young and not officially endorsed. [S] None is reported to handle Georgian payment providers.
- **CS-Cart, OpenCart, PrestaShop, Magento merchants** have no first-party support. Developer guides rate PrestaShop and Magento as high-effort custom work. [S]
- **Custom-built retailers** would have to implement the protocol themselves.
- **Everyone else does nothing**, because nothing yet forces the issue in Georgia (section 9).

Global adoption context [S]: one tracker counted about 8,000 verified UCP stores by mid-June 2026, roughly 99% on Shopify. A Cloudflare scan in November 2026 found a UCP manifest on 4.7% of 115,468 popular sites. Adoption outside Shopify is thin everywhere, which is both the gap and a warning about pull.

---

## 7. Integration approaches and the businesses each one reaches

Current product state, from `docs/PLAN.md`: WooCommerce connector (declarative definition, small C# adapter, PHP companion plugin) and a Generic custom REST connector are built. CS-Cart, OpenCart and courier connectors are listed as later work.

| Approach | Reaches | Stores | Status | Effort per merchant |
|---|---|---:|---|---|
| WooCommerce connector + companion plugin | WooCommerce | 1,700 – 2,250 | Built | Low: install plugin, connect |
| CS-Cart connector (REST API + add-on) | CS-Cart | 105 – 250 | Roadmap | Low once built |
| OpenCart connector (extension; core API is thin) | OpenCart | 85 – 195 | Roadmap | Low once built |
| Generic REST connector, declarative mapping | Custom builds, nopCommerce, Bitrix, PrestaShop, Magento | Tens to low hundreds of merchants worth pursuing [A] | Built | High: per-merchant mapping, and the merchant must expose or build an API |
| Platform partnership (embed in Komero, Sellit) | Local SaaS merchants | Unknown | Not started | One integration covers every merchant on the platform |
| Catalogue feed only (no checkout) | Any store with a product feed | Broadest | Not built | Low, but delivers discovery without transactions |

**Headline numbers for the pitch** [E]:

- **Supported today:** about 2,000 WooCommerce stores (range 1,700–2,250), 50–79% of detectable Georgian storefronts depending on tracker.
- **With the two roadmap connectors:** about 2,300–2,500 stores, roughly 85% of detectable .ge storefronts (Aguko: 78.85 + 3.77 + 2.99 = 85.6%).
- **Not addressable or not needed:** Shopify stores (already covered), and the 30.6% of online sellers (about 3,100) who sell only through marketplaces and delivery apps. [E]

**Penetration scenarios.** Pricing and conversion are [A]; there is no evidence yet on what a Georgian merchant will pay for UCP. The price anchor is Komero's entry plan at 99 GEL/month [V, vendor site]; UCP.tools sells validation and hosting from $9/month [S].

| Scenario | Base | Penetration | Merchants | ARR at 100 GEL/month |
|---|---:|---:|---:|---:|
| Conservative, WooCommerce only | 2,000 | 5% | 100 | GEL 120,000 |
| Base, with roadmap connectors | 2,400 | 10% | 240 | GEL 288,000 |
| Optimistic | 2,400 | 20% | 480 | GEL 576,000 |

Subscription revenue from Georgia alone is small in every scenario. A transaction-fee model on the large custom retailers, or regional expansion, is what changes the size of the business.

---

## 8. Technical challenges and limitations

| Area | Challenge | Evidence |
|---|---|---|
| **Payments** | Georgian card acquiring runs through Bank of Georgia, TBC (Flitt), Credo, Liberty, Keepz, UniPay. Plugins are fragmented and mostly distributed outside WordPress.org, so capabilities vary by store. Whether each accepts externally issued tokens or saved-card charges is unconfirmed; `docs/PLAN.md` already lists this as an open question. Payze closed its Georgian acquiring business in 2025. | Flitt's WooCommerce plugin: 200+ active installs; QuickPay.ge multi-bank plugin: 10+; Credo: 20+ [M, WordPress.org API]. Payze closure [S, competitor's site]. |
| **Cash on delivery** | About 90% of Georgian companies still offer cash payment. An agent checkout that requires a card token will not match how many orders are actually paid. | [V] G&T |
| **Custom builds** | The highest-value merchants have private APIs with no common schema. Each is a separate integration, and many will need to build endpoints first. | [M] 60% of sampled top sites |
| **WooCommerce variance** | Self-hosted stores differ in PHP and WooCommerce versions, plugin conflicts, hosting quality and whether the REST API is reachable. Support cost scales with merchant count. | General; no Georgian data [A] |
| **OpenCart** | The core API is limited and version-fragmented (2.x, 3.x, 4.x), so a connector needs its own extension per major version. | [A], to confirm in connector research |
| **CS-Cart** | Paid licence; the local reseller (cscart.ge) sells its own add-ons for Georgian banks. Partner or compete. | [V] vendor site |
| **Stock accuracy** | G&T lists "synchronizing stocks" as an operational difficulty for Georgian merchants. Agents selling out-of-stock items will damage trust quickly. | [V] |
| **Delivery** | Delivery speed, regional coverage and courier shortages are the market's main constraint. Shipping options and quotes must come from the store or a courier connector. | [V] G&T |
| **Localisation** | Georgian-script catalogues, GEL pricing, ka/en/ru locales. Product data quality for agent consumption is untested. | [A] |
| **Protocol churn** | UCP has had four dated releases through August 2026. Hand-written models (ADR-0011) must track each one. | [S] |
| **Measurement limits** | Trackers cannot see back-end stacks behind JavaScript front ends, and miss stores on non-.ge domains. | This report |

---

## 9. Demand: the hard question

**Evidence against near-term demand**

- Google's UCP checkout is limited to products eligible in the US, Canada and Australia, for participating merchants; the UK appears in the terms but is not live. [S] Georgia is not listed anywhere.
- No source found shows any AI agent completing purchases from Georgian merchants today.
- 96% of Georgian companies do not sell online at all. [V] The ones that do are focused on delivery, stock and courier problems. [V]
- Global non-Shopify UCP adoption is thin. [S]
- Free third-party WooCommerce UCP plugins already exist. [S]

**Evidence for it**

- The market is compounding at 20%+ and local retail e-commerce is forecast to quadruple by 2030. [V]
- Georgian consumers already buy heavily from foreign platforms: cross-border is 5.8% of retail turnover versus 2.2% local. [V] Agent-driven shopping will favour whichever merchants are machine-readable; Georgian merchants that are not will lose more share to Temu and Amazon. This is the strongest pitch argument, and it is an inference. [A]
- Local awareness exists: Forbes Georgia ran a piece on Georgia's opportunity in agentic commerce, a 2026 academic paper assesses Georgia's readiness, and Galt & Taggart names AI integration as the sector's first "next step". [V for existence; contents not reviewed in depth]
- A local SaaS competitor (Sellit) already markets an MCP server so ChatGPT and Claude can operate a shop. [S] Competitors moving is a demand signal.
- No vendor was found offering UCP with Georgian payment providers. [S, absence of evidence]

**Local competitors and partners**

| Player | What it is | Relevance |
|---|---|---|
| Komero | Georgian SaaS store builder from 99 GEL/month; native TBC and BOG payments, couriers, FINA ERP sync | Could add UCP natively; also a partner candidate |
| Sellit | Georgian no-code store builder; BOG, Flitt, Keepz; MCP server | Closest to agentic commerce locally |
| QuickPay.ge | Payment aggregator with plugins for WooCommerce, nopCommerce, WHMCS | Natural channel partner: already inside the stores we target |
| cscart.ge | CS-Cart reseller with Georgian bank add-ons | Channel to CS-Cart merchants |
| Web agencies (Weblier, Archam, Wevosoft and others) | Build custom and WooCommerce stores; one quotes from 1,900 GEL | Channel to merchants; each agency controls many stores |
| UCPhub, WebToffee, others | Global third-party UCP plugins | Free alternatives without Georgian payment support |

---

## 10. Opportunity score

Scored for Georgia as a standalone market, per the research framework.

| Factor | Weight | Score | Reasoning |
|---|---:|---:|---|
| Problem severity | 20% | 4 | No merchant is losing sales to this today |
| Problem frequency | 15% | 4 | Agent checkout is not live in Georgia |
| Willingness to pay | 15% | 4 | No evidence; free plugins exist |
| Market size | 10% | 4 | About 2,000–2,500 addressable stores |
| Customer accessibility | 10% | 7 | Concentrated: a handful of banks, one aggregator, a few dozen agencies |
| Existing competition | 10% | 6 | No local UCP offering; global free plugins |
| Differentiation potential | 10% | 7 | Georgian payments, GEL, ka locale, SMS identity linking, cash on delivery |
| Founder / MVP feasibility | 5% | 9 | Product is built through Phase 11 |
| Expansion potential | 5% | 7 | Same PHP platforms dominate neighbouring markets [A] |

**Weighted score: 5.2 / 10 — weak to uncertain as a standalone Georgian business; the uncertainty is almost entirely demand timing.**

## 11. Recommendation and next actions

**VALIDATE FIRST.** The supply side is well evidenced: we know how many stores exist, what they run, and that one built connector reaches most of them. The demand side is unevidenced. Do not present Georgia as a large market; present it as a small, well-mapped, fast-growing one where we can be first, with a connector set that travels.

**For the pitch deck, the defensible claims are:**

1. GEL 3.5bn market in 2024, GEL 10.7bn forecast for 2030 (Galt & Taggart).
2. About 10,000 companies sell online; only 4% of companies, against 21% in the EU.
3. About 2,000 stores run WooCommerce, which we support today; about 85% of detectable storefronts are covered once CS-Cart and OpenCart ship.
4. The top retailers are custom-built, and our Generic REST connector is the path to them.
5. Cross-border platforms already take more than twice the retail share of local merchants; agent-readiness is a defensive necessity.

**Claims to avoid:** any revenue figure presented as a forecast; "most of Georgian e-commerce" without saying "by store count"; mixing TBC and Galt & Taggart totals; any statement that agents can buy from Georgian stores today.

**Next actions, in priority order**

1. Confirm in a browser the tracker figures that blocked automated access (BuiltWith, WMTips, AfterShip, Store Leads country report). One afternoon; turns [S] into [V].
2. Interview 10–15 merchants across WooCommerce and custom builds. Ask what they would pay and what would trigger a purchase. This is the single largest gap in the evidence.
3. Approach QuickPay.ge and one bank's e-commerce team (TBC/Flitt or BOG) about distribution. A channel partner solves both reach and the payment-token question.
4. Get written confirmation of which Georgian payment plugins accept external tokens or saved-card charges (already an open item in `docs/PLAN.md`).
5. Sign two or three pilot merchants: one WooCommerce store, one large custom retailer via Generic REST. A live case is worth more in the pitch than any number here.
6. Establish which AI shopping surfaces actually work for users in Georgia today (Gemini, ChatGPT, Copilot) and for which merchants. Check Google's Merchant Center help page directly.
7. Read the Georgian-language full version of the Galt & Taggart report and Geostat's "ICT in Enterprises 2025" for platform and channel detail not in the English summary.
8. Size one neighbouring market (Armenia or Azerbaijan) with the same method to support the expansion claim.
9. Decide the pricing model to test: subscription for the long tail, transaction fee for large retailers.

---

## 12. Sources

**Read directly**

- Galt & Taggart, *E-commerce in Georgia*, December 2025 (presentation): https://ramad.bog.ge/galt/B85BV4a6-ENG_E-commerce-in-Georgia_29.12.25_ENG.pdf
- Galt & Taggart, *E-commerce sector in Georgia* (full report, 29 Dec 2025): https://ramad.bog.ge/galt/ENG-E-commerce-sector-in-Georgia_Report.pdf
- Aguko, Ecommerce market share in Georgia (.ge), updated 6 Dec 2026: https://www.aguko.com/cat/ecommerce/ge
- WordPress.org plugin directory API (install counts): https://wordpress.org/plugins/flitt-payment-gateway-for-woocommerce/ , https://wordpress.org/plugins/quickpay-ge-for-woocommerce/
- Project documents: `docs/PLAN.md`, `docs/research/woocommerce/REPORT.md`

**Search-result extracts and press summaries (not opened directly)**

- TBC Capital e-commerce 9M 2025 (image-based PDF): https://tbccapital.ge/static/file/202512184710-final-tbc-capital-ecom-9m2025-dec2025-eng.pdf
- Commersant on the TBC Capital report: https://commersant.ge/en/news/business/georgian-e-commerce-market-shows-35-annual-growth-tbc-capital
- Georgia Today on the G&T forecast: https://georgiatoday.ge/georgias-e-commerce-market-accelerates-toward-gel-10-7-billion-by-2030/
- WMTips, e-commerce platforms in Georgia: https://www.wmtips.com/technologies/e-commerce/country/ge/
- AfterShip, e-commerce statistics Georgia: https://www.aftership.com/ecommerce/statistics/regions/ge
- Store Leads, WordPress stores in Georgia: https://storeleads.app/reports/technology/Wordpress/country/GE
- BuiltWith, Georgian e-commerce sites: https://builtwith.com/ecommerce/georgia/
- BTU on Geostat's 2025 enterprise ICT survey: https://btuai.ge/en/ai-is-blurring-the-line-between-sales-and-marketing-what-it-means-for-georgia/
- Geostat business register: https://www.geostat.ge/en/modules/categories/64/business-register
- ISET Policy Institute, SME digitalisation in Georgia: https://iset-pi.ge/storage/media/other/2025-09-15/d14138b0-9234-11f0-9205-a3ee28231f11.pdf
- Forbes Georgia on agentic commerce: https://forbes.ge/en/from-search-to-intent-georgia-s-opportunity-in-the-era-of-agentic-commerce/
- *Agentic Commerce: Global Trends and Georgia's Readiness*: https://www.researchgate.net/publication/415221658_AGENTIC_COMMERCE_GLOBAL_TRENDS_AND_GEORGIA'S_READINESS
- Komero: https://www.komero.ge/en · Sellit: https://sellit.ge/en · QuickPay.ge: https://quickpay.ge/en/wordpress-plugin · CS-Cart Georgia: https://cscart.ge/en/addons/
- UCP status and adoption: https://universalcommerceprotocol.fr/en/google-shopify-ucp/ , https://blog.bogozi.com/universal-commerce-protocol-update/
- UCP country availability: https://ppc.land/google-adds-the-uk-canada-and-australia-to-its-ai-checkout-terms/ , https://klepha.com/blog/google-agentic-checkout-ucp
- WooCommerce and other platforms' UCP support: https://virtina.com/woocommerce-ucp-guide/ , https://www.macronimous.com/blog/intro-to-ucp-for-developers/ , https://ucphub.ai/
- .ge domain counts: https://en.wikipedia.org/wiki/.ge , https://nicenic.com/domain/ge-domain-registration.php

---

## Appendix A. Storefront fingerprinting method

On 6 December 2026 I requested the home page of about 125 domains of well-known or plausibly named Georgian retailers and matched the response headers and HTML against platform signatures (WooCommerce, Shopify, OpenCart, CS-Cart, 1C-Bitrix, PrestaShop, Magento, nopCommerce, Next.js, Nuxt, Angular, React, Laravel, ASP.NET, and session-cookie names). 75 returned a usable page; the rest did not resolve, blocked the request, or timed out.

Limits:

- The domain list was assembled by hand and favours large brands. It is not a random sample and says nothing about the long tail.
- Classification was automated and not confirmed by hand. A first pass over-matched Magento on a loose pattern and was corrected; other false matches may remain.
- Some responding domains may not be shops.
- A JavaScript front end hides the back end, so "custom JavaScript front end" does not identify the server language.
- Two large retailers (gorgia.ge, aversi.ge) returned 403 and are unclassified.

A proper version of this would take the top 200–300 Georgian retail sites by traffic from Semrush or Similarweb and verify each by hand. That is a one-day task and would give a pitch-quality figure for the custom-build share.
