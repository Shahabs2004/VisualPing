@echo off
setlocal

echo Publishing multi-file release...
dotnet publish VisualPing.csproj -c Release -r win-x64 -p:SatelliteResourceLanguages=en -o ./publish/release
if errorlevel 1 goto :error

echo Publishing small single-file release...
dotnet publish VisualPing.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:SatelliteResourceLanguages=en -o ./publish/single-file
if errorlevel 1 goto :error

echo Publishing self-contained single-file release...
dotnet publish VisualPing.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:SatelliteResourceLanguages=en -o ./publish/single-file-selfcontained
if errorlevel 1 goto :error

echo Done.
goto :end

:error
echo Publish failed.

:end
pause