@echo off
setlocal
cd /d "%~dp0"
if not exist "bootstrap.pyw" (
 echo Copy both repair files into your extracted Jibbers launcher folder.
 echo They must be beside Start Mod Studio.cmd.
 pause
 exit /b 1
)
if not exist "python\python.exe" (
 echo Launcher Python files are missing. Extract the full launcher ZIP first.
 pause
 exit /b 1
)
"python\python.exe" "repair_bootstrap.py"
if errorlevel 1 (
 echo Repair could not complete. Send a screenshot of this window.
) else (
 echo You can now reopen Start Mod Studio.cmd.
)
pause
