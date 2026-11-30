# Waitlist API image. Multi-stage: the SDK builds, the runtime image ships.
# Build context is products/waitlist/backend (see docker-compose.yml / CI).
#
# Building inside the SDK image means the net8.0 build does not depend on the host SDK — handy on a
# dev box that only has a newer .NET installed (see <RollForward> in Waitlist.csproj).

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restore first, with only the project file copied, so the layer caches until dependencies change.
COPY src/Waitlist.csproj ./src/
RUN dotnet restore ./src/Waitlist.csproj

COPY src/ ./src/
RUN dotnet publish ./src/Waitlist.csproj -c Release -o /app/publish --no-restore

# Runtime: no SDK, no source.
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
COPY --from=build /app/publish ./

# Listen on 8080 (the .NET 8 image default) — not published to the host; nginx proxies to it.
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

# Run as the image's non-root user.
USER $APP_UID

ENTRYPOINT ["dotnet", "Waitlist.dll"]
