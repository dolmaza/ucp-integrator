# The pages a person sees

These are the user-door pages of the Flitt AP2 layer, taken on 6 December 2026 from the service running locally in the offline profile (simulated card and charges) with sample data. The approval page for a purchase over the limits is being built and is not shown yet.

Every page says at the bottom that the sign-in is a demo with no real identity check. A badge marks anything simulated.

## 1. Sign in

![Sign-in page](screens/1-sign-in.jpg)

## 2. Card

The card is saved at Flitt; the layer keeps only a token and the masked number.

![Card page with a saved card](screens/2-card.jpg)

## 3. Allow limits for the agent

The agent proposes limits; the person reads them in plain sentences and presses Allow or Refuse. The short code must match the one the agent shows in its chat. Text sent by the agent is boxed and labelled as not verified.

![Limits confirmation page](screens/3-limits-confirm.jpg)

## 4. Home

Purchases waiting for approval come first, then limits waiting for an answer, the active limits with the budget bar (spent, reserved, left), and recent purchases with their state. Items and totals are read from the checkout the shop's gateway signed, never from text the agent sent.

![Home page with limits, budget and purchases](screens/4-home.jpg)

## 5. Demo switches

For a demonstration: make the next charge decline, and see which Flitt modes are real or simulated.

![Demo switches page](screens/5-demo-switches.jpg)

## 6. Audit log

Every action is one entry in a hash chain; the page checks the whole chain on each view.

![Audit log page](screens/6-audit.jpg)
