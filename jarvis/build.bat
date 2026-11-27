@echo off
setlocal
cd /d "%~dp0"

if not exist ".venv\Scripts\python.exe" (
    echo Creation de l'environnement Python...
    python -m venv .venv
    if errorlevel 1 goto :error
)

echo Installation des dependances...
".venv\Scripts\python.exe" -m pip install --upgrade pip
".venv\Scripts\python.exe" -m pip install -r requirements.txt -r requirements-dev.txt
if errorlevel 1 goto :error

echo Fabrication de l'icone...
".venv\Scripts\python.exe" tools\make_icon.py

echo Construction de Jarvis.exe...
".venv\Scripts\python.exe" -m PyInstaller --noconfirm --clean jarvis.spec
if errorlevel 1 goto :error

echo.
echo Portable : dist\Jarvis\Jarvis.exe

rem Inno Setup s'installe soit pour l'utilisateur, soit pour la machine.
set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"

if exist "%ISCC%" (
    echo Construction de l'installateur...
    "%ISCC%" installer\Jarvis.iss
    if errorlevel 1 goto :error
    echo Installateur : installer\Output\Jarvis-Setup-1.0.0.exe
) else (
    echo Inno Setup 6 absent : l'installateur .exe n'est pas cree.
    echo Installe-le avec : winget install JRSoftware.InnoSetup
)

echo.
pause
exit /b 0

:error
echo.
echo La construction a echoue.
pause
exit /b 1
