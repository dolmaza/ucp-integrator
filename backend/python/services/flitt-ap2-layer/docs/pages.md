# The pages a person sees

These are the user-door pages of the Flitt AP2 layer, taken on 6 December 2026 from the service running locally in the offline profile (simulated card and charges) with sample data.

Every page says at the bottom that the sign-in is a demo with no real identity check. A badge marks anything simulated.

## 1. Sign in

![Sign-in page](screens/1-sign-in.jpg)

## 2. Card

The card is saved at Flitt; the layer keeps only a token and the masked number.

![Card page with a saved card](screens/2-card.jpg)

## 3. Allow limits for the agent

The agent proposes limits; the person reads them in plain sentences and presses Allow or Refuse. The short code must match the one the agent shows in its chat. Text sent by the agent is boxed and labelled as not verified. The two consent pages are in Georgian first, with English below in smaller type.

![Limits confirmation page](screens/3-limits-confirm.jpg)

## 4. Approve one purchase over the limits

When a purchase breaks a limit, the agent is told to wait and the person sees this page. It shows what the shop signed, which limits the purchase breaks and by how much, and what is left in the budget. Approval covers this one purchase only.

![Approval page](screens/7-approval.jpg)

## 5. Home

Purchases waiting for approval come first, then limits waiting for an answer, the active limits with the budget bar (spent, reserved, left), and recent purchases with their state. Items and totals are read from the checkout the shop's gateway signed, never from text the agent sent.

![Home page with limits, budget and purchases](screens/4-home.jpg)

## 6. Demo switches

For a demonstration: make the next charge decline, and see which Flitt modes are real or simulated.

![Demo switches page](screens/5-demo-switches.jpg)

## 7. Audit log

Every action is one entry in a hash chain; the page checks the whole chain on each view.

![Audit log page](screens/6-audit.jpg)
