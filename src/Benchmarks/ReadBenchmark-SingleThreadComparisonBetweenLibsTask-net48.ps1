Push-Location ./ReadBenchmark
try {
    dotnet build --configuration Release --framework "net48"
    dotnet run --configuration Release --framework "net48" --filter "*SingleThreadComparisonBetweenLibsTask*" --no-build
}
finally {
    Pop-Location
}