// The checkout flow up to ready_for_complete, then cancel: create (store prices the cart), add an address (store
// quotes delivery), pick an option and a discount code, read it back, cancel. Every step re-reads the platform cart
// and re-signs the checkout (ADR-0003), so this is the gateway's heaviest path short of payment.
// Completion is left out: each completed checkout places a real order and the mock shop's stock runs out within
// seconds at load (120 units of the product); /complete runs beside it at COMPLETE_PER_MIN (default 0 = off;
// 30 keeps a 2-minute run inside the stock).
//   docker compose -f docker-compose.yml -f perf/docker-compose.perf.yml run --rm k6 run /scripts/checkout.js
import { ucp, thresholdsFor } from './lib.js'

const rate = Number(__ENV.RATE || 10)
const completePerMinute = Number(__ENV.COMPLETE_PER_MIN || 0)

const address = {
  street_address: '12 Rustaveli Ave',
  address_locality: 'Tbilisi',
  address_country: 'GE',
  first_name: 'Nino',
  last_name: 'Beridze',
  phone_number: '+995555123456',
  district: 'Mtatsminda',
}
const buyer = { email: 'load@example.ge' }

function body(fulfillment, codes) {
  return {
    line_items: [{ item: { id: '103' }, quantity: 1 }],
    buyer,
    fulfillment,
    discounts: codes ? { codes } : undefined,
  }
}

const shipping = (option) => ({
  methods: [{ type: 'shipping', destinations: [address], groups: option ? [{ selected_option_id: option }] : undefined }],
})

const scenarios = {
  checkout: {
    executor: 'ramping-arrival-rate',
    exec: 'checkoutFlow',
    startRate: 1,
    timeUnit: '1s',
    preAllocatedVUs: 50,
    maxVUs: 300,
    stages: [
      { target: rate, duration: '30s' },
      { target: rate, duration: __ENV.DURATION || '2m' },
      { target: 0, duration: '10s' },
    ],
  },
}
if (completePerMinute > 0) {
  scenarios.complete = {
    executor: 'constant-arrival-rate',
    exec: 'completeFlow',
    rate: completePerMinute,
    timeUnit: '1m',
    duration: __ENV.DURATION || '2m',
    preAllocatedVUs: 10,
  }
}

const operations = ['checkout.create', 'checkout.address', 'checkout.select', 'checkout.get', 'checkout.cancel']
export const options = {
  scenarios,
  thresholds: thresholdsFor(completePerMinute > 0 ? [...operations, 'checkout.complete'] : operations, 600, 1500),
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
}

function readyCheckout() {
  const created = ucp('POST', '/ucp/v1/checkout-sessions', body(), 'checkout.create')
  if (!created) return null
  const path = `/ucp/v1/checkout-sessions/${created.id}`
  const addressed = ucp('PUT', path, body(shipping()), 'checkout.address')
  if (!addressed) return null
  const option = addressed.fulfillment.methods[0].groups[0].options[0].id
  ucp('PUT', path, body(shipping(option), ['WELCOME10']), 'checkout.select')
  ucp('GET', path, undefined, 'checkout.get')
  return path
}

export function checkoutFlow() {
  const path = readyCheckout()
  if (path) ucp('POST', `${path}/cancel`, {}, 'checkout.cancel')
}

export function completeFlow() {
  const path = readyCheckout()
  if (!path) return
  const pay = {
    payment: { instruments: [{ id: 'instr_1', handler_id: 'cash_on_delivery', type: 'cash_on_delivery' }] },
    risk_signals: {},
  }
  ucp('POST', `${path}/complete`, pay, 'checkout.complete')
}
