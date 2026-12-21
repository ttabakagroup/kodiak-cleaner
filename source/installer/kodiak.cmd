@echo off
rem Kodiak Cleaner's command: kodiak /help lists the switches. Settings > Command Line > Run Kodiak Cleaner from the Command Line.
if "%~1"=="" (
  start "" "%~dp0KodiakCleaner.exe"
  exit /b 0
)
"%~dp0KodiakCleaner.exe" %*
exit /b %ERRORLEVEL%
