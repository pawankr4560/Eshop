FROM mcr.microsoft.com/dotnet/sdk:10.0 AS restore
WORKDIR /src
COPY . .
RUN dotnet restore src/Services/Inventory/Inventory.StockProvisioning/Inventory.StockProvisioning.csproj

FROM restore AS publish
RUN dotnet publish src/Services/Inventory/Inventory.StockProvisioning/Inventory.StockProvisioning.csproj \
    --configuration Release --no-restore --output /app/publish

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app
COPY --from=publish /app/publish .
USER app
ENTRYPOINT ["dotnet", "Inventory.StockProvisioning.dll"]
