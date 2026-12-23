# RandCheck

RandCheck compares grocery prices across South African online stores, so shoppers don't have to check each store by hand. It's free to use and has no login.

> Status: phase 1. Pick n Pay grocery prices are collected every morning (06:00 SAST, inside the hours its robots.txt allows) and can be searched and compared side by side with Makro prices on the site. Makro and Game are paused since their bot protection began refusing us (2026-12-16).
> The plan, stack and backlog are in the RandCheck MVP plan doc.

## Stack

| Part | Technology |
| --- | --- |
| Website | Blazor WebAssembly (.NET 10), static files on S3 + CloudFront |
| API | ASP.NET Core Minimal API on AWS Lambda, behind API Gateway HTTP API |
| Price collectors | .NET Lambda functions (phase 1) |
| Database | DynamoDB (phase 1) |
| Infrastructure | AWS CDK in C# |
| CI/CD | GitHub Actions; AWS sign-in through OIDC |

## Repository layout

```
src/
  RandCheck.Web/          Blazor WebAssembly site
  RandCheck.Api/          Minimal API (runs locally or in Lambda)
  RandCheck.Core/         shared models, pack-size parser, unit prices
  RandCheck.Collectors/   store adapters (one per store)
  RandCheck.Infra/        AWS CDK app (dev and prod stacks)
tests/
  RandCheck.Core.Tests/   xUnit
  RandCheck.Api.Tests/    xUnit + in-memory API
docs/                     decision records, AWS setup, store terms checks
.github/                  workflows, PR template, Dependabot
```

## Run it locally

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Node.js 22 is only needed for the CDK CLI.

```bash
dotnet restore RandCheck.slnx
dotnet test RandCheck.slnx

# API on http://localhost:5000: /health, /api/search?q=canola%20oil, /api/stats,
# /api/unit-price?title=Clover%20Milk%202L&price=39.99
# Search returns nothing locally unless TABLE_NAME points at a DynamoDB table.
dotnet run --project src/RandCheck.Api --urls http://localhost:5000

# Website
dotnet run --project src/RandCheck.Web
```

Before you push, run `dotnet format RandCheck.slnx`. CI fails on formatting differences and on any compiler warning.

## How we work

- `main` is protected. Every change goes through a pull request that needs green CI and one review.
- Use short branches named `feat/…`, `fix/…` or `chore/…`, and write [Conventional Commit](https://www.conventionalcommits.org/) messages.
- Every merge to `main` deploys to **dev**. A tag like `v0.1.0` deploys to **prod** after approval.
- Never commit secrets. AWS access comes only through the OIDC role (see [docs/aws-setup.md](docs/aws-setup.md)).
- Before writing an adapter for a store, check its robots.txt and terms. Record what you found in [docs/store-terms.md](docs/store-terms.md).

## Cost

The project is designed to run at zero cost on AWS always-free allowances. For details, see [docs/aws-setup.md](docs/aws-setup.md).
