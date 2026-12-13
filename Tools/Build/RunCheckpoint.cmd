@echo off
setlocal
cd /d "%~dp0\..\.."
where python >nul 2>nul
if not errorlevel 1 goto run_python
where py >nul 2>nul
if not errorlevel 1 goto run_py_launcher
echo Python 3 was not found on PATH.
exit /b 9009
:run_python
python -u "Tools\Build\checkpoint.py" %*
exit /b %errorlevel%
:run_py_launcher
py -3 -u "Tools\Build\checkpoint.py" %*
exit /b %errorlevel%
