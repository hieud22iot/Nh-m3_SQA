#!/usr/bin/env sh
set -eu
if [ ! -f .env ]; then
  cp .env.example .env
  echo "Đã tạo .env từ .env.example. Hãy đổi secret trước khi triển khai công khai."
fi
docker compose up --build -d
echo "Frontend: http://localhost:3000"
echo "Gateway:  http://localhost:8081"
echo "RabbitMQ: http://localhost:15672"
echo "Kiểm tra: docker compose ps"
