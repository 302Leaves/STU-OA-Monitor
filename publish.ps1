Remove-Item -Recurse -Force .\build
Remove-Item -Recurse -Force .\publish

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-x64-fdd
Remove-Item -Recurse -Force .\build

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-x64-scd
Remove-Item -Recurse -Force .\build

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-x86-fdd
Remove-Item -Recurse -Force .\build

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-x86-scd
Remove-Item -Recurse -Force .\build

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-arm64-fdd
Remove-Item -Recurse -Force .\build

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-arm64-scd
Remove-Item -Recurse -Force .\build
