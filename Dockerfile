# Two images from one build: `app` runs the site, `migrator` updates the database before the app starts.
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /source
COPY . .
RUN dotnet tool restore
RUN dotnet publish src/EllieAppointment.Web --configuration Release --output /out/app
RUN dotnet ef migrations bundle --configuration Release \
    --project src/EllieAppointment.Migrations --startup-project src/EllieAppointment.Web \
    --output /out/migrator/efbundle

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS migrator
WORKDIR /migrator
COPY --from=build /out/migrator .
USER $APP_UID
ENTRYPOINT ["./efbundle"]

# Last, so a plain `docker build .` makes the app.
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS app
WORKDIR /app
COPY --from=build /out/app .
# Uploaded files, keys, and saved emails. A volume mounted here takes this ownership when it is first created.
RUN mkdir -p App_Data/emails && chown -R $APP_UID App_Data
USER $APP_UID
ENTRYPOINT ["dotnet", "EllieAppointment.Web.dll"]
