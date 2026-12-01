@echo off
rem Kodiak Cleaner's command: kodiak /help lists the switches. Settings > General > Run Kodiak Cleaner From the Command Line.
if "%~1"=="" (
  start "" "%~dp0KodiakCleaner.exe"
  exit /b 0
)
"%~dp0KodiakCleaner.exe" %*
exit /b %ERRORLEVEL%
