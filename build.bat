@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe

if not exist "%CSC%" (
    echo [Error] csc.exe not found at %CSC%
    exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu ^
    /win32icon:assets\app.ico ^
    /out:LiteFence.exe ^
    /r:System.dll ^
    /r:System.Drawing.dll ^
    /r:System.Windows.Forms.dll ^
    /r:System.Runtime.Serialization.dll ^
    /r:System.Xml.dll ^
    src\Program.cs src\Config.cs src\NativeMethods.cs src\Win11Renderer.cs src\BoxBoundsSolver.cs src\FenceBoxForm.cs src\FenceManager.cs

if %errorlevel% neq 0 (
    echo [Error] Build failed.
    exit /b %errorlevel%
)

echo [OK] Built LiteFence.exe successfully.
