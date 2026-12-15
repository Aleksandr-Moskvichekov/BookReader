# BookReader

## Local secrets

The API signing key and EF design-time database connection are not stored in tracked files. For local development, store them in .NET User Secrets for the API project:

```powershell
$bytes = New-Object byte[] 32
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$secret = [Convert]::ToBase64String($bytes)
$rng.Dispose()
dotnet user-secrets set "Jwt:Secret" $secret --project .\BookReader\BookReader.csproj
dotnet user-secrets set "ConnectionStrings:bookdb" "<local connection string>" --project .\BookReader\BookReader.csproj
```

For deployment, provide `Jwt__Secret` and `ConnectionStrings__bookdb` through the deployment platform's secret/environment-variable configuration. The AppHost supplies the runtime database connection to the API when running with Aspire; `ConnectionStrings:bookdb` is also needed by EF design-time commands.
