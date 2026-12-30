Push-Location ./WriteBenchmark
try {
    dotnet build --configuration Release --framework "net48"
    dotnet run --configuration Release --framework "net48" --filter "*MultiThreadComparisonBetweenLibsTask*" --no-build
}
finally {
    Pop-Location
}