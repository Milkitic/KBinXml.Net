Push-Location ./WriteBenchmark
try {
    dotnet build --configuration Release --framework "net10.0"
    dotnet run --configuration Release --framework "net10.0" --filter "*SingleThreadComparisonBetweenLibsTask*" --no-build
}
finally {
    Pop-Location
}