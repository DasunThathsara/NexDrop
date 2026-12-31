@echo off
cd /d "%~dp0"
if exist "build\windows\NexDrop\NexDrop.exe" (
    start "" "build\windows\NexDrop\NexDrop.exe"
) else (
    dotnet run --project "windows\NexDrop\NexDrop.csproj" -c Release -p:UseSharedCompilation=false --disable-build-servers
)
