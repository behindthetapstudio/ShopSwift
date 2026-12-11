# ShopSwift — Project 1 of the Azure program (Behind the Tap)

A real e-commerce store built with .NET 10. It starts as one ASP.NET Core app and ends as microservices, the way real teams grow.
Target: 16 detailed episodes (12–15 min each), junior → mid. Every Azure resource stays on a free tier or free monthly amount;
anything with no free option runs locally in Docker and is marked **local-only**.

## Episode map

| # | Title | Azure services | Code tag |
|---|---|---|---|
| 1 | What we're building + the monolith (Blazor storefront, products, cart) | — (local) | `s01` |
| 2 | Azure SQL Database (free offer) + EF Core migrations | Azure SQL Database | `s02` |
| 3 | Product images in Blob Storage + SAS vs managed identity | Blob Storage, Managed Identity | `s03` |
| 4 | Secrets the right way | Key Vault, Managed Identity | `s04` |
| 5 | Feature flags without redeploys | App Configuration | `s05` |
| 6 | Sign-in for customers | Entra External ID | `s06` |
| 7 | Deployment slots + autoscale concepts (swap with zero downtime) | App Service | `s07` |
| 8 | Splitting the monolith: Catalog API + Orders API | App Service, PostgreSQL Flexible Server | `s08` |
| 9 | The cart in Cosmos DB (free tier) | Cosmos DB | `s09` |
| 10 | Messaging: OrderPlaced on Service Bus | Service Bus | `s10` |
| 11 | Serverless: Notifications with Azure Functions + email | Functions, Communication Services (email) | `s11` |
| 12 | The order saga with Durable Functions | Durable Functions | `s12` |
| 13 | Events + workflows: Event Grid on new images, Logic App refund approval | Event Grid, Logic Apps | `s13` |
| 14 | Product search | Azure AI Search (free tier) | `s14` |
| 15 | One front door for APIs + the admin panel | API Management (Consumption), Static Web Apps | `s15` |
| 16 | Containers + Kubernetes finale, monitoring the whole system | Container Registry, AKS*, Application Insights | `s16` |

### Where "free" needs care (to confirm against the pricing pages before recording)
- **Deployment slots (Ep 7)** need a Standard plan or higher; F1 has none. The episode uses a short-lived S1 plan paid from
  the free-account credit and deleted the same session, or shows the same blue/green idea with two F1 apps.
- **Service Bus (Ep 10)** has no free tier; the Basic tier charges per million operations (cents for a demo).
- **Communication Services email (Ep 11)** charges per email sent (fractions of a cent).
- These three are tiny and covered by the free-account credit, but they are not ₹0 forever, so each episode says so on screen.

\* AKS has no always-free node pool. Episode 16 runs the cluster locally with `kind` and shows the AKS deploy as an optional,
deleted-within-the-hour demo covered by the free account credit. Azure Managed Redis has no free tier, so the cache runs as a
local Redis container (**local-only**). SMS needs a paid phone number, so Communication Services covers email only.

## Episode 17: the finale
A full walkthrough of the finished store, then the whole system deployed to Azure end to end with one command:
`./scripts/deploy-all.sh` (and `./scripts/deploy-all.sh cleanup` to delete it all).

## Shorts
"Azure in 60 Seconds" #11–#26: one or two Shorts per episode on its main idea.

## Voice
Narration uses the channel's local voice, so there is no character budget.
