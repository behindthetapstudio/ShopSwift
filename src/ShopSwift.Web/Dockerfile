# Episode 16: build in the SDK image, run in the small ASP.NET runtime image as a non-root user.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/ShopSwift.Contracts/ src/ShopSwift.Contracts/
COPY src/ShopSwift.Web/ src/ShopSwift.Web/
RUN dotnet publish src/ShopSwift.Web -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "ShopSwift.Web.dll"]
