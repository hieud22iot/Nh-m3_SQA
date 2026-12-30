@echo off
cd /d "%~dp0"
setlocal
if not exist .env (
  copy .env.example .env >nul
  echo Da tao .env tu .env.example. Hay doi secret truoc khi deploy cong khai.
)
echo [BIEN SO VN FINAL] Dang build va khoi dong he thong...
docker compose up --build -d
if errorlevel 1 (
  echo.
  echo Khoi dong that bai. Chay: docker compose logs --tail=200
  exit /b 1
)
echo.
echo Frontend: http://localhost:3000
echo Gateway:  http://localhost:8081
echo RabbitMQ: http://localhost:15672
start http://localhost:3000
