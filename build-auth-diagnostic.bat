@echo off
setlocal
cd /d "%~dp0"
echo [BienSoVN] Build rieng AuthService va ghi log chi tiet...
docker compose build auth-service --no-cache --progress=plain > build-auth.log 2>&1
type build-auth.log
if errorlevel 1 (
  echo.
  echo Build that bai. Gui file build-auth.log de kiem tra loi compiler.
  exit /b 1
)
echo.
echo AuthService build thanh cong.
exit /b 0
