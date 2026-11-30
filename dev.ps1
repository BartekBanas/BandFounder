$ErrorActionPreference = 'Stop'

Push-Location -LiteralPath $PSScriptRoot
try {
    npx.cmd --yes --package=concurrently@10.0.7 --package=wait-on@9.5.1 -- `
        concurrently --kill-others --names api,web `
        'cd Backend/BandFounder/BandFounder.Api && dotnet run --launch-profile https' `
        'wait-on --log --timeout 120000 tcp:127.0.0.1:7095 && npm --prefix Frontend/BandFounder run dev -- --strictPort'
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
