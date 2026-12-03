// The whole purchase: a student signs in, picks a course, creates an order, and PayOS confirms it by webhook.
// Needs the fake gateway (PayOS__UseFakeGateway=true, see docker-compose.loadtest.yml): its checkout URL carries the order code.
//   VUS (default 10), DURATION (default 30s)
//
// Outcomes that are part of normal business and not failures: 409 on creating an order (already enrolled in that course, or an
// order is still awaiting payment). Anything else that is not 200 counts as a failure.
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Counter, Rate } from 'k6/metrics';
import { API, login, accessTokenOf, authHeaders, findStudents, signedWebhook, pick } from './lib.js';

const unexpected = new Rate('unexpected_failures');
const purchases = new Counter('purchases_completed');
const alreadyOwned = new Counter('orders_conflict_409');

export const options = {
  scenarios: {
    shoppers: {
      executor: 'constant-vus',
      vus: Number(__ENV.VUS || 10),
      duration: __ENV.DURATION || '30s',
    },
  },
  thresholds: {
    unexpected_failures: ['rate<0.01'],
    'http_req_duration{name:POST /orders}': ['p(95)<1000'],
    'http_req_duration{name:POST /orders/webhook}': ['p(95)<1000'],
  },
};

export function setup() {
  const students = findStudents(Number(__ENV.VUS || 10));
  const token = accessTokenOf(login(students[0]));
  const courses = http.get(`${API}/courses?pageSize=100`, { tags: { name: 'GET /courses' } });
  const items = courses.json('data.items') || [];
  return { students, courses: items.map((c) => ({ id: c.courseID, price: c.price || 0 })), token };
}

let token = null;
let email = null;

export default function (data) {
  // One account per VU, signed in once
  if (!token) {
    email = data.students[(__VU - 1) % data.students.length];
    token = accessTokenOf(login(email));
  }

  const course = pick(data.courses);
  const created = http.post(`${API}/orders`, JSON.stringify({ courseId: course.id, selectedCouponIds: [] }),
    { ...authHeaders(token), tags: { name: 'POST /orders' } });

  if (created.status === 409) {
    alreadyOwned.add(1);
    unexpected.add(false);
    sleep(0.2);
    return;
  }

  const created200 = check(created, { 'order created': (r) => r.status === 200 });
  unexpected.add(!created200);
  if (!created200) return;

  const checkoutUrl = created.json('data.checkoutUrl') || '';
  const requiresPayment = created.json('data.requiresPayment');
  if (!requiresPayment) {
    purchases.add(1); // a free course is paid already
    return;
  }

  const match = checkoutUrl.match(/checkout\/(\d+)$/);
  if (!check(match, { 'checkout url carries the order code (fake gateway on?)': (m) => m !== null })) {
    unexpected.add(true);
    return;
  }

  const paid = http.post(`${API}/orders/webhook`, signedWebhook({ orderCode: Number(match[1]), amount: Math.floor(course.price) }),
    { headers: { 'Content-Type': 'application/json' }, tags: { name: 'POST /orders/webhook' } });
  const paidOk = check(paid, { 'webhook accepted': (r) => r.status === 200 });
  unexpected.add(!paidOk);
  if (paidOk) purchases.add(1);
}
