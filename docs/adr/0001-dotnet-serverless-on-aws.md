# 1. .NET 10 serverless on AWS

- Status: accepted
- Date: 2026-12-10

## Context

RandCheck must be free to use and must run at zero hosting cost. The team prefers .NET.

## Decision

- Use C# on .NET 10 (LTS) for everything. Modern .NET runs on AWS Lambda. The older Windows-only .NET Framework does not.
- The website is Blazor WebAssembly, served as static files from S3 + CloudFront.
- The API is ASP.NET Core Minimal API on Lambda, behind API Gateway HTTP API.
- Price data goes in DynamoDB, which has always-free storage.
- Infrastructure is AWS CDK in C#. Deploys run from GitHub Actions through OIDC.

## Consequences

- Blazor WebAssembly makes the first page load heavier, and search engines index it less well. We'll revisit this if SEO matters.
- .NET Lambdas can start slowly after sitting idle. If that becomes noticeable, consider Native AOT.
- No paid scraping proxies. If a store blocks collection, it waits until it agrees to provide a feed or gives permission.
