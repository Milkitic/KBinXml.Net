Push-Location ./ReadBenchmark
try {
    dotnet build --configuration Release --framework "net10.0"
    dotnet run --configuration Release --framework "net10.0" --filter "*MultiThreadComparisonBetweenLibsTask*" --no-build
}
finally {
    Pop-Location
}
