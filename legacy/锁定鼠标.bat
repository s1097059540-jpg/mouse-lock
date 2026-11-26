@echo off
chcp 65001 >nul
title 鼠标锁定 MouseLock
cd /d "%~dp0"

rem ============================================================
rem  双击这个文件即可锁定鼠标，擦完鼠标按 ESC 退出。
rem  想加密码：把下面的 PASSWORD= 后面写上密码，例如 PASSWORD=1234
rem  想自动解锁：把 MINUTES= 后面写上分钟数，例如 MINUTES=5
rem ============================================================
set PASSWORD=
set MINUTES=

set ARGS=
if not "%PASSWORD%"=="" set ARGS=%ARGS% --password %PASSWORD%
if not "%MINUTES%"=="" set ARGS=%ARGS% --minutes %MINUTES%

start "" "%~dp0MouseLock.exe" %ARGS%
exit
