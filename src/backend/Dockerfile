# Build context: the repository root. Targets: api, public-api, cli.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY . .
RUN dotnet restore src/backend/Api --locked-mode \
 && dotnet restore src/backend/PublicApi --locked-mode \
 && dotnet restore src/backend/Cli --locked-mode
RUN dotnet publish src/backend/Api -c Release --no-restore -o /out/api \
 && dotnet publish src/backend/PublicApi -c Release --no-restore -o /out/public-api \
 && dotnet publish src/backend/Cli -c Release --no-restore -o /out/cli

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
USER $APP_UID

FROM runtime AS api
COPY --from=build /out/api .
ENTRYPOINT ["dotnet", "SirketKarnesi.Api.dll"]

FROM runtime AS public-api
COPY --from=build /out/public-api .
ENTRYPOINT ["dotnet", "SirketKarnesi.PublicApi.dll"]

FROM runtime AS cli
COPY --from=build /out/cli .
ENTRYPOINT ["dotnet", "/app/SirketKarnesi.Cli.dll"]
