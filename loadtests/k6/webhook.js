// The PayOS webhook endpoint on its own: signature verification and the lookup of an unknown order.
// Anonymous endpoint, so it is the one that the internet can hit. Mix: mostly valid, some forged.
//   RATE (default 30/s), DURATION (default 30s), FORGED (share of forged requests, default 0.1)
import http from 'k6/http';
import { check } from 'k6';
import { Rate } from 'k6/metrics';
import { API, signedWebhook } from './lib.js';

const unexpected = new Rate('unexpected_failures');
const forgedShare = Number(__ENV.FORGED || 0.1);

export const options = {
  scenarios: {
    webhooks: {
      executor: 'constant-arrival-rate',
      rate: Number(__ENV.RATE || 30),
      timeUnit: '1s',
      duration: __ENV.DURATION || '30s',
      preAllocatedVUs: 20,
      maxVUs: 200,
    },
  },
  thresholds: {
    unexpected_failures: ['rate<0.01'],
    'http_req_duration{name:POST /orders/webhook}': ['p(95)<300'],
  },
};

export default function () {
  const forged = Math.random() < forgedShare;
  // An order that does not exist here: the valid path ends in "Ignored" (PayOS also sends such test webhooks)
  const orderCode = 900000000 + Math.floor(Math.random() * 99999999);
  const body = signedWebhook({ orderCode, amount: 50000, tamper: forged });

  const response = http.post(`${API}/orders/webhook`, body, {
    headers: { 'Content-Type': 'application/json' },
    tags: { name: 'POST /orders/webhook' },
  });

  const expected = forged ? 400 : 200;
  const ok = check(response, { [`status is ${expected}`]: (r) => r.status === expected });
  unexpected.add(!ok);
}
