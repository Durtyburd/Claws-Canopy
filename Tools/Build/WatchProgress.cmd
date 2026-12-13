@echo off
rem Read-only live monitor. Close the window or press Ctrl+C to stop.
title Game development - live project progress
cd /d "%~dp0..\.."
:refresh
cls
echo LIVE GAME DEVELOPMENT - COMMAND PROMPT
echo %date% %time%
echo Project: %cd%
echo.
echo AUTOMATED CHECKPOINT
if exist "prototype-validation\checkpoint-status.txt" type "prototype-validation\checkpoint-status.txt"
echo.
echo LATEST UNITY TASK
if exist "prototype-result.txt" type "prototype-result.txt"
echo.
echo LAST HOST PLAY CHECK
if exist "prototype-play-result.txt" type "prototype-play-result.txt"
echo.
echo LAST FOREST CHECK
if exist "forest-play-result.txt" type "forest-play-result.txt"
echo.
echo PACKAGED GAMEPLAY FILE - LAST UPDATE
if exist "Builds\RecoveryPrototype\ClawCanopyPrototype_Data\Managed\Assembly-CSharp.dll" dir /a:-d /t:w "Builds\RecoveryPrototype\ClawCanopyPrototype_Data\Managed\Assembly-CSharp.dll"
echo.
echo Refreshing every 3 seconds. Close this window or press Ctrl+C to stop.
timeout /t 3 /nobreak >nul
goto refresh
