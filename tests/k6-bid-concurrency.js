import http from 'k6/http';
import { check } from 'k6';

export const options = { vus: 30, iterations: 60 };
const BASE_URL = __ENV.BASE_URL || 'http://localhost:8081/api';
const TOKEN = __ENV.TOKEN;
const AUCTION_ID = __ENV.AUCTION_ID;

export default function () {
  const amount = Number(__ENV.START_AMOUNT || 100000000) + (__ITER * Number(__ENV.STEP_PRICE || 5000000));
  const response = http.post(`${BASE_URL}/bids`, JSON.stringify({ auctionId: AUCTION_ID, bidAmount: amount }), {
    headers: {
      'Content-Type': 'application/json',
      Authorization: `Bearer ${TOKEN}`,
      'X-Idempotency-Key': `k6-${__VU}-${__ITER}`
    }
  });
  check(response, {
    'expected bid result': (r) => [201, 409, 403, 429].includes(r.status),
    'no server error': (r) => r.status < 500
  });
}
