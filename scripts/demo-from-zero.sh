#!/usr/bin/env bash
set -euo pipefail
BASE_URL="${BASE_URL:-http://localhost:8081/api}"

json_get() { python -c "import sys,json; data=json.load(sys.stdin); print(data$1)"; }

ADMIN_JSON=$(curl -fsS -X POST "$BASE_URL/auth/login" -H 'Content-Type: application/json' -d '{"email":"admin@bienso.vn","password":"Admin@123456"}')
ADMIN_TOKEN=$(printf '%s' "$ADMIN_JSON" | json_get "['accessToken']")
BIDDER_JSON=$(curl -fsS -X POST "$BASE_URL/auth/login" -H 'Content-Type: application/json' -d '{"email":"bidder1@bienso.vn","password":"Bidder@123456"}')
BIDDER_TOKEN=$(printf '%s' "$BIDDER_JSON" | json_get "['accessToken']")

read -r REG_START REG_END START END <<EOF_TIMES
$(python - <<'PY'
from datetime import datetime, timezone, timedelta
n=datetime.now(timezone.utc)
print(*(x.isoformat().replace('+00:00','Z') for x in [n-timedelta(minutes=1),n+timedelta(seconds=12),n+timedelta(seconds=15),n+timedelta(seconds=90)]))
PY
)
EOF_TIMES

AUCTION_JSON=$(curl -fsS -X POST "$BASE_URL/auctions" -H "Authorization: Bearer $ADMIN_TOKEN" -H 'Content-Type: application/json' -d "{\"plateNumber\":\"30K-999.99\",\"provinceCode\":\"30\",\"vehicleType\":\"Ô tô\",\"description\":\"Phiên demo tự động\",\"registrationStartTime\":\"$REG_START\",\"registrationEndTime\":\"$REG_END\",\"startTime\":\"$START\",\"endTime\":\"$END\",\"startingPrice\":100000000,\"stepPrice\":5000000,\"depositAmount\":20000000,\"publish\":true}")
AUCTION_ID=$(printf '%s' "$AUCTION_JSON" | json_get "['auctionId']")
echo "Auction: $AUCTION_ID"

curl -fsS -X POST "$BASE_URL/auctions/$AUCTION_ID/registrations" -H "Authorization: Bearer $BIDDER_TOKEN" | python -m json.tool
sleep 3
curl -fsS -X POST "$BASE_URL/payments/deposits/$AUCTION_ID/confirm" -H "Authorization: Bearer $BIDDER_TOKEN" | python -m json.tool

echo "Waiting for auction start..."
sleep 18
curl -fsS -X POST "$BASE_URL/bids" -H "Authorization: Bearer $BIDDER_TOKEN" -H 'Content-Type: application/json' -H "X-Idempotency-Key: demo-$AUCTION_ID-1" -d "{\"auctionId\":\"$AUCTION_ID\",\"bidAmount\":100000000}" | python -m json.tool

echo "Open UI: http://localhost:3000/room/$AUCTION_ID"
