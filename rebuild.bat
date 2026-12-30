@echo off
setlocal
cd /d "%~dp0"
echo [BienSoVN] Dung va xoa container cu...
docker compose down --remove-orphans
if errorlevel 1 goto :error

echo [BienSoVN] Xoa build cache cu cua project...
docker builder prune -f
if errorlevel 1 goto :error

echo [BienSoVN] Build lai toan bo, khong dung cache...
docker compose build --no-cache --progress=plain
if errorlevel 1 goto :error

echo [BienSoVN] Khoi dong he thong...
docker compose up -d
if errorlevel 1 goto :error

echo [BienSoVN] Cho cac dich vu khoi dong...
timeout /t 15 /nobreak >nul

docker compose ps
echo.
echo Giao dien: http://localhost:3000
echo Gateway:   http://localhost:8081
start http://localhost:3000
exit /b 0

:error
echo.
echo Build/khoi dong that bai. Chay build-auth-diagnostic.bat neu can log compiler chi tiet.
exit /b 1
