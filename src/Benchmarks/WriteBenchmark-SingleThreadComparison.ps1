Push-Location ./WriteBenchmark
try {
    dotnet build --configuration Release --framework "net10.0"
    dotnet run --configuration Release --framework "net10.0" --filter "*SingleThreadComparison1*" --no-build
}
finally {
    Pop-Location
}