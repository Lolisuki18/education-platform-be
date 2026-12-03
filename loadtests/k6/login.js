// Sign-in throughput and latency. Passwords are hashed on purpose (slow), so this is the CPU-bound endpoint.
//   RATE (iterations/s, default 10), DURATION (default 30s)
import { check } from 'k6';
import { Rate } from 'k6/metrics';
import { login, accessTokenOf, findStudents, pick } from './lib.js';

const unexpected = new Rate('unexpected_failures');

export const options = {
  scenarios: {
    logins: {
      executor: 'constant-arrival-rate',
      rate: Number(__ENV.RATE || 10),
      timeUnit: '1s',
      duration: __ENV.DURATION || '30s',
      preAllocatedVUs: 20,
      maxVUs: 200,
    },
  },
  thresholds: {
    unexpected_failures: ['rate<0.01'],
    'http_req_duration{name:POST /auth/login}': ['p(95)<1500'],
  },
};

export function setup() {
  return { students: findStudents(Number(__ENV.ACCOUNTS || 20)) };
}

export default function (data) {
  const response = login(pick(data.students));
  const ok = check(response, {
    'status is 200': (r) => r.status === 200,
    'returns an access token': (r) => !!accessTokenOf(r),
  });
  unexpected.add(!ok);
}
