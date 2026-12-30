@echo off
setlocal
cd /d "%~dp0"
echo [1/3] Removing old frontend container and image...
docker compose rm -sf frontend 2>nul
docker image rm biensovn-complete-frontend 2>nul

echo [2/3] Building frontend without cache...
docker compose --progress=plain build --no-cache --pull frontend
if errorlevel 1 (
  echo.
  echo Frontend build failed. Review the error above.
  pause
  exit /b 1
)

echo [3/3] Starting the complete stack...
docker compose up -d
if errorlevel 1 (
  pause
  exit /b 1
)

docker compose ps
echo.
echo Open: http://localhost:3000
pause
