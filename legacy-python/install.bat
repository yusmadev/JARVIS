@echo off
cd /d "%~dp0"
echo Creation de l'environnement Python...
python -m venv .venv
if errorlevel 1 goto :error
".venv\Scripts\python.exe" -m pip install --upgrade pip
echo Installation des dependances (environ 200 Mo)...
".venv\Scripts\python.exe" -m pip install -r requirements.txt
if errorlevel 1 goto :error
echo.
echo Installation terminee. Lance jarvis.bat.
pause
exit /b 0

:error
echo.
echo L'installation a echoue. Verifie que Python 3.11+ est installe.
pause
exit /b 1
