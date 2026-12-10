// Shared helpers for the k6 scenarios. See loadtests/README.md for how to run them.
import http from 'k6/http';
import crypto from 'k6/crypto';
import { fail } from 'k6';

export const BASE_URL = (__ENV.BASE_URL || 'http://localhost:8081').replace(/\/$/, '');
export const API = `${BASE_URL}/api/v1`;

// The demo data of the development stack (Database__SeedDemoData=true): student<N>@gmail.com, one shared password.
export const DEMO_PASSWORD = __ENV.DEMO_PASSWORD || 'Demo@Dev-only-1';
// Must equal PayOS__ChecksumKey of the API under test (the development compose file uses this placeholder)
export const CHECKSUM_KEY = __ENV.PAYOS_CHECKSUM_KEY || 'dev-checksum-key';

const JSON_HEADERS = { 'Content-Type': 'application/json' };

export function login(email, password = DEMO_PASSWORD) {
  const response = http.post(`${API}/auth/login`, JSON.stringify({ email, password }), {
    headers: JSON_HEADERS,
    tags: { name: 'POST /auth/login' },
  });
  return response;
}

export function accessTokenOf(response) {
  try {
    return response.json('data.accessToken');
  } catch (e) {
    return null;
  }
}

export function authHeaders(token) {
  return { headers: { ...JSON_HEADERS, Authorization: `Bearer ${token}` } };
}

/**
 * Finds demo students that can sign in. The demo data has ~540 users and about 5% of them are teachers, so some
 * student<N> numbers do not exist. Runs once, in setup(), at a pace the login lockout and rate limits tolerate.
 */
export function findStudents(count) {
  const emails = ['leninh2004@gmail.com'];
  for (let i = 1; i <= 543 && emails.length < count; i++) {
    const email = `student${i}@gmail.com`;
    if (accessTokenOf(login(email))) emails.push(email);
  }
  if (emails.length === 0) fail('No demo student could sign in: is the API running with Database__SeedDemoData=true?');
  return emails;
}

/** A PayOS webhook body, signed the way PayOS does it: HMAC-SHA256 over the sorted "key=value" pairs of data. */
export function signedWebhook({ orderCode, amount, code = '00', checksumKey = CHECKSUM_KEY, tamper = false }) {
  const data = {
    accountNumber: '12345678',
    amount,
    code: '00',
    counterAccountBankId: '',
    counterAccountBankName: '',
    counterAccountName: '',
    counterAccountNumber: '',
    currency: 'VND',
    desc: 'success',
    description: `Thanh toan DH${orderCode}`,
    orderCode,
    paymentLinkId: `plink-${orderCode}`,
    reference: `ref-${orderCode}`,
    transactionDateTime: '2026-12-03 10:00:00',
    virtualAccountName: '',
    virtualAccountNumber: '',
  };

  const text = Object.keys(data)
    .sort()
    .map((key) => `${key}=${data[key]}`)
    .join('&');
  const signature = crypto.hmac('sha256', checksumKey, text, 'hex');

  // A tampered body keeps the signature of the original, so it must be refused
  if (tamper) data.amount = amount + 1;

  return JSON.stringify({ code, desc: 'success', success: code === '00', data, signature });
}

export function pick(list) {
  return list[Math.floor(Math.random() * list.length)];
}
