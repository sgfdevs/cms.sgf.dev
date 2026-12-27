# Springfield Devs CMS

This repository runs the [Umbraco](https://umbraco.com/) backoffice and APIs for [sgf.dev](https://sgf.dev). Run the [SvelteKit frontend](https://github.com/sgfdevs/sgf.dev/tree/rewrite) separately to view published pages. The CMS does not serve public HTML pages or member account forms.

Releases publish the `ghcr.io/sgfdevs/cms.sgf.dev` image without deploying it to staging or production.

## Run the site locally

Install the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) and [Docker with Compose](https://docs.docker.com/compose/install/). Start Docker, then run these commands from the root of a fresh clone:

```sh
docker compose up -d
dotnet run --project src/SgfDevs.LocalSeeder
dotnet run --project src/SgfDevs.Web
```

The seeder sets up Umbraco with sample pages, images and member accounts. Run it once, with the CMS stopped.

Open [localhost:15084](http://localhost:15084/). The CMS redirects you to the Umbraco backoffice. You can skip the seeder on future runs.

To stop the CMS, press `Ctrl+C`, then run `docker compose down`. Your changes and uploads will still be there next time.

## Local backoffice and email

Sign in to the local backoffice with `admin@example.test` and `LocalAdmin!123`.

Mailpit catches email from the local CMS. Open your inbox at [localhost:18025](http://localhost:18025/).

## Password reset links

Set `SGFDevs:Site:PublicOrigin` to the public SvelteKit origin, not the CMS address. For local development, set `SGFDevs__Site__PublicOrigin=http://localhost:5173` if SvelteKit runs on port 5173. Use HTTPS except on loopback. Don't include a path, query string, fragment or credentials.

The CMS gets the reset page path from the published Reset Password page under Home. Password recovery is unavailable if the origin is missing or invalid, the page is unpublished or email isn't configured.

## Working with Umbraco

We use [uSync](https://docs.jumoo.co.uk/usync/) to keep the Umbraco schema in Git. For example, adding a field to the Event document type changes the schema. Filling in that field for a specific event changes the content.

Make schema changes in your local backoffice. When you save, uSync writes the changes to [`uSync/v18`](src/SgfDevs.Web/uSync/v18). Review and commit those files with your code. After pulling changes, restart the site to import the latest schema.

On every startup, staging and production validate and import the schema bundled with the release before serving requests. If either step fails, the site won't start. Both environments restrict schema edits in the backoffice.

Each environment keeps its own content, media and member accounts. Deployments don't import them. Never commit production data.

## Delivery API

The Local profile enables Umbraco's Delivery API. Its OpenAPI document is available at `/umbraco/openapi/delivery.json`.

On first startup, collection queries can return no results while Umbraco builds its index. You can still fetch individual pages by path.

## Checking C# style and running tests

Use multiline braces for `if`, `else` and loops, including early returns. Auto-properties can stay on one line. The solution build checks these rules in the CMS, seeder and tests.

```sh
dotnet build SgfDevs.slnx
dotnet test tests/SgfDevs.Tests --no-build
```

The integration tests require Docker but not Docker Compose. Each run seeds an isolated CMS with fresh fictional data.

```sh
dotnet test tests/SgfDevs.IntegrationTests
```

## Resetting your local CMS

To start over, stop the site, delete `src/SgfDevs.Web/umbraco/Data` and run `docker compose down --volumes` from the repository root. This removes your local database and uploaded media.

Run the [startup commands](#run-the-site-locally) again to create a fresh site.

## Contributing

Found a bug or have an idea for the CMS? [Open an issue](https://github.com/sgfdevs/cms.sgf.dev/issues) or send us a pull request.
