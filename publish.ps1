# 发布「你咋还不喝水啊」单文件 exe（ADR 0002）
# 铁律：每次发布先清掉全部旧产物，全仓库只保留一份权威 exe，防止拿到过时版本。
# 用法：在仓库根目录执行  ./publish.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

# 1. 清掉所有旧产物
foreach ($p in @("$root\publish", "$root\dist")) {
    if (Test-Path $p) {
        Remove-Item $p -Recurse -Force
        Write-Host "已清理旧产物: $p"
    }
}

# 2. 发布单文件 exe
dotnet publish "$root\src\WaterReminder.App\WaterReminder.App.csproj" -c Release -r win-x64 `
    --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o "$root\publish\win-x64"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# 3. 唯一分发位置：dist\WaterReminder\（exe + 可选的图标自定义 Assets + 用户使用说明）
New-Item -ItemType Directory -Force "$root\dist\WaterReminder\Assets" | Out-Null
Copy-Item "$root\publish\win-x64\WaterReminder.exe" "$root\dist\WaterReminder\"
Copy-Item "$root\src\WaterReminder.App\Assets\app.ico" "$root\dist\WaterReminder\Assets\"
Copy-Item "$root\dist-template\*" "$root\dist\WaterReminder\"

$exe = Get-Item "$root\dist\WaterReminder\WaterReminder.exe"
Write-Host ("`n发布完成 -> {0}  ({1:N1} MB)" -f $exe.FullName, ($exe.Length / 1MB))
Write-Host "分发请用这个；publish\ 只是中间产物，可随时删除。"
