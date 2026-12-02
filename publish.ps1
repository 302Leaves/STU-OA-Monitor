Remove-Item -Recurse -Force .\build
Remove-Item -Recurse -Force .\publish

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-x64-fd
Remove-Item -Recurse -Force .\build

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-x64-sc
Remove-Item -Recurse -Force .\build

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-x86-fd
Remove-Item -Recurse -Force .\build

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-x86-sc
Remove-Item -Recurse -Force .\build

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-arm64-fd
Remove-Item -Recurse -Force .\build

dotnet publish src\StuOaMonitor.App\StuOaMonitor.App.csproj -p:PublishProfile=win-arm64-sc
Remove-Item -Recurse -Force .\build