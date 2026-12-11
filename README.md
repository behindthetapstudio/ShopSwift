# ShopSwift

An e-commerce store built step by step on **.NET 10 + Azure**, from a single app to microservices.
Project 1 of the free Azure course on the **Behind the Tap** YouTube channel.

- Episode guide: [docs/EPISODES.md](docs/EPISODES.md)
- Each episode has a git tag (`s01` … `s17`) so you can check out exactly what was built.

## Run it

Episodes 1–7 (one app):
```bash
git checkout s07
cd src/ShopSwift.Web && dotnet run          # http://localhost:5100
```

From Episode 8 (three apps, three terminals):
```bash
dotnet run --project src/ShopSwift.Catalog.Api    # http://localhost:5201
dotnet run --project src/ShopSwift.Orders.Api     # http://localhost:5202
dotnet run --project src/ShopSwift.Web            # http://localhost:5100
```
Everything runs on SQLite locally; `docker compose up` starts the emulators used from Episode 3 on.

## Deploy everything to Azure
```bash
az login
./scripts/deploy-all.sh          # about 20-25 minutes
./scripts/deploy-all.sh cleanup  # delete it all when you are done
```
