@echo off
cd /d "%~dp0"
echo CANH BAO: Lenh nay se xoa toan bo database va du lieu demo.
choice /M "Tiep tuc"
if errorlevel 2 exit /b 0
docker compose down -v
docker compose up --build -d
