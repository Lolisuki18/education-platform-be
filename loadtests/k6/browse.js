// What anonymous visitors do all day: the course catalogue, one course, its reviews. These public listings are what an
// output cache protects, so this is the scenario to compare before and after touching any caching.
//   RATE (default 100/s), DURATION (default 30s), PAGES (distinct catalogue pages in rotation, default 20),
//   SEARCH (share of requests that search a title nobody searched before, so they always miss the cache; default 0.2)
import http from 'k6/http';
import { check } from 'k6';
import { Rate } from 'k6/metrics';
import { API, pick } from './lib.js';

const unexpected = new Rate('unexpected_failures');

export const options = {
  scenarios: {
    visitors: {
      executor: 'constant-arrival-rate',
      rate: Number(__ENV.RATE || 100),
      timeUnit: '1s',
      duration: __ENV.DURATION || '30s',
      preAllocatedVUs: 50,
      maxVUs: 300,
    },
  },
  thresholds: {
    unexpected_failures: ['rate<0.01'],
    'http_req_duration{name:GET /courses}': ['p(95)<500'],
    'http_req_duration{name:GET /courses/{id}}': ['p(95)<500'],
    'http_req_duration{name:GET /courses/{id}/reviews/feed}': ['p(95)<500'],
  },
};

export function setup() {
  const response = http.get(`${API}/courses?pageSize=50`, { tags: { name: 'GET /courses' } });
  const items = response.json('data.items') || [];
  if (items.length === 0) throw new Error('The catalogue is empty: is the API running with Database__SeedDemoData=true?');
  return { courseIds: items.map((c) => c.courseID) };
}

export default function (data) {
  const roll = Math.random();
  let response;
  let name;

  if (roll < Number(__ENV.SEARCH || 0.2)) {
    name = 'GET /courses';
    response = http.get(`${API}/courses?pageSize=12&title=${Math.random().toString(36).slice(2, 9)}`, { tags: { name } });
  } else if (roll < 0.7) {
    name = 'GET /courses';
    const page = 1 + Math.floor(Math.random() * Number(__ENV.PAGES || 20));
    response = http.get(`${API}/courses?pageSize=12&pageIndex=${page}`, { tags: { name } });
  } else if (roll < 0.9) {
    name = 'GET /courses/{id}';
    response = http.get(`${API}/courses/${pick(data.courseIds)}`, { tags: { name } });
  } else {
    name = 'GET /courses/{id}/reviews/feed';
    response = http.get(`${API}/courses/${pick(data.courseIds)}/reviews/feed?limit=10`, { tags: { name } });
  }

  unexpected.add(!check(response, { 'status is 200': (r) => r.status === 200 }));
}
