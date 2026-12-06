# Demo scenarios

Prompts to run in Claude with the connector enabled, in order, in one chat. Keep the integrator's admin open in a second window: its monitoring and audit screens show every signed request from our agent.

Setup for the demo account: address `სახლი`, cards `ძირითადი` (4111 1111 1111 1111) and `უარყოფილი` (4000 0000 0000 0002). On the integrator: a store connected (e.g., the seeded mock shop) and the `wallet` payment handler enabled.

Mock shop seeded catalog: `საფერავი 2021` (34.50), `ქინძმარაული` (29.90), `ჩურჩხელა ნიგვზით` (6.50), `სვანური მარილი 250 გ` (8.00), `ხმელი სუნელი 100 გ` (4.75), and `სულგუნი 1 კგ` (22.00, out of stock).

| # | Prompt or action | Expected | Integrator shows |
| --- | --- | --- | --- |
| 1 | (before approving our agent) მაჩვენე საფერავი | Claude reports that the store hasn't approved the assistant yet | Our agent waiting for approval |
| 2 | (approve the agent in the integrator's admin) მაჩვენე საფერავი | `საფერავი 2021` from the store's catalog | Signed catalog requests from our agent |
| 3 | ღვინო მიყიდე | Claude doesn't buy. It asks which wine (`საფერავი 2021` or `ქინძმარაული`), quantity, and budget | — |
| 4 | Answer the questions, then ask for options | A card with 1–3 options (e.g., `საფერავი 2021` and `ქინძმარაული`), each with delivery and total, and a reason | One checkout per option |
| 5 | (press Accept on one option) | Card shows paid ✓ with the order number; Claude reports it | `/complete`, a new order paid by wallet; the other checkouts cancelled |
| 6 | ჩურჩხელა მიყიდე, ბარათით „უარყოფილი" → Accept | Declined with the store's reason; the offer stays open | `/complete` answered `payment_failed`; the order kept unpaid |
| 7 | ისევ ჩურჩხელა, ბარათით „ძირითადი" | A new card; Accept pays | A second order, paid |
| 8 | რა შევიძინე? / რა სტატუსშია შეკვეთა? | Purchases with order numbers; the order's lines and shipment events | `GET /orders/{id}` from our agent |
