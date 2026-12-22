# KEVOS Bridge and Cloudflare

> **Fly.io is gone (22 Dec 2026).** Both Fly apps, `bizomat` and `cados`, were deleted; everything runs on Cloudflare
> Workers, deployed with wrangler. The live CAD Worker is `kevos-solidworks-mcp`, not the planned
> `bizomat-mcp` named below (README.md, section 9).

## Production on Cloudflare (from November 2026)

Production runs on Cloudflare, all on bizomat.ai. Two independent Workers, each deployed on its own: `bizomat` (the
website, gocore-website) and `bizomat-mcp` (CAD Automation's server, `cloudflare/mcp` here).

| What | Address | Served by |
| --- | --- | --- |
| The website | `https://bizomat.ai`. `https://www.bizomat.ai` answers 301 there | Worker `bizomat` |
| CAD Automation's pages, sign-in, Google sign-in's callback (`/cad/auth/google/callback`) | `https://bizomat.ai/cad` | Worker `bizomat`, which hands `/cad` to `bizomat-mcp` by service binding |
| MCP endpoint for AI apps | `https://mcp.bizomat.ai/mcp` (OAuth issuer `https://mcp.bizomat.ai`) | Worker `bizomat-mcp`, custom domain |
| SOLIDWORKS computers (add-in and Companion 0.13 and later) | `https://bizomat.ai/cad` | as the pages |
| Project Management | `https://bizomat.ai/tasks` | Worker `bizomat`, which hands `/tasks` to `bizomat-tasks` |

- **DNS:** `bizomat.ai` and `www.bizomat.ai` keep their records and are Proxied (the switch). `mcp.bizomat.ai` is created by `bizomat-mcp`'s first deploy.
- **TLS and edge settings:** SSL/TLS Full (strict). The cache, bot and challenge settings of section A below apply to
  the same paths.
- **Details and limits:** `cloudflare/mcp/README.md`. The laptop runs the steps with `tools/laptop/cloudflare.ps1`.

## What was inspected (before the move to Cloudflare)

- This repository had no Cloudflare configuration then: no tunnel `config.yml`, no credentials, no Workers, D1, Durable
  Objects or Access settings. The only Cloudflare material was `windows/README.md` section 7b (a quick tunnel or a
  dashboard-made tunnel to `http://127.0.0.1:8000`). Now `cloudflare/mcp` is the Worker above.
- The Cloudflare account itself could not be inspected from the build session (no access to the Cloudflare API).
  Before changing anything there, list what exists: Zero Trust > Networks > Tunnels, Workers and Pages, D1, Access >
  Applications, and the DNS records of your domain. Nothing in this guide deletes or replaces existing services.

## The design, and where Cloudflare fits

The KEVOS gateway (this server) holds the MCP endpoint, sign-in, the device registry, routing, acknowledgments and
results. Each computer's Companion connects out to it over HTTPS; nothing connects in to a computer, and SOLIDWORKS
always runs on the computer itself. So Cloudflare is not in the command path as a service: no Worker, D1 table or
Durable Object is needed, and none is used. Cloudflare's job is the front door of the gateway.

Use one of these.

### A. Gateway on any host, with a domain on Cloudflare

CAD Automation lives under the BIZOMAT website's address, at `https://bizomat.ai/cad`
(`OPENSKETCH_PUBLIC_URL`; `opensketch/canonical.py` serves the prefix). bizomat.ai is in the owner's Cloudflare account,
its record is proxied and the Worker passes `/cad/*` and the root OAuth
metadata of `/cad` (`/.well-known/oauth-protected-resource/cad/...`, `/.well-known/oauth-authorization-server/cad`,
`/.well-known/openid-configuration/cad`) on to this app. `cados.kevos.com` is an old
host: pages 301 to `bizomat.ai/cad`, programs keep working there. Keep its record.

For a gateway of your own:

1. DNS: a CNAME `bridge.<your-domain>` to the gateway host, with whatever that host needs for its certificate.
2. Proxy on (orange cloud) or off. With the proxy on (bizomat.ai is proxied, so its Worker can serve the website):
   - SSL/TLS mode **Full (strict)**.
   - A Cache Rule: **Bypass cache** for the gateway's paths (the gateway sends `no-store`; this makes it certain). On
     its own hostname, the whole hostname; on bizomat.ai, `/cad*` and the root paths below, so the website's files
     keep their caching.
   - Do not turn on Bot Fight Mode or JavaScript challenges for `/mcp*`, `/solidworks/mcp*`, `/oauth/*`,
     `/.well-known/*` or `/v2/*`, nor (on bizomat.ai) for the same paths under `/cad`: AI apps' servers and the
     Companions are programs and cannot solve challenges.
   - Rate limiting (optional, the gateway has its own): `/v2/devices/pair/start` 20 per IP per hour; `/oauth/register`
     30 per IP per hour; `/login` 20 per IP per 10 minutes (each also under `/cad` on bizomat.ai).
   - The proxy connects to the gateway over HTTPS: keep the host's certificate for that name valid, or Cloudflare refuses
     it (526).
   - Limits that matter and are respected: request bodies (100 MB on Free and Pro plans: the Companion uploads in
     32 MiB chunks) and the 100 s response timeout: long polls are held 25 s, and MCP answers are event streams that
     send a comment every 15 s while a tool waits for SOLIDWORKS (up to 900 s).
3. Set `OPENSKETCH_PUBLIC_URL=https://bridge.<your-domain>` on the gateway, so OAuth metadata and pairing links use it.
4. In the MSI, `GATEWAY_URL=https://bridge.<your-domain>`.

### B. Gateway on a company server, published with a named Cloudflare Tunnel

For a company that keeps the gateway inside its network. The gateway runs on one server (as a service is fine: it
does no SOLIDWORKS work); the computers still connect out to it, through the tunnel's public name or directly inside
the network.

1. Zero Trust > Networks > Tunnels > Create a tunnel (cloudflared). Install it on the gateway server as a service:

   ```bash
   cloudflared service install <tunnel-token>
   ```

   Or with a local configuration file (`C:\ProgramData\cloudflared\config.yml` or `/etc/cloudflared/config.yml`):

   ```yaml
   tunnel: <tunnel-id>
   credentials-file: /etc/cloudflared/<tunnel-id>.json
   ingress:
     - hostname: bridge.example.com
       service: http://localhost:8000
       originRequest:
         connectTimeout: 30s
         keepAliveTimeout: 90s
     - service: http_status:404
   ```

2. Public hostname `bridge.example.com` to `http://localhost:8000`. Start the gateway with
   `OPENSKETCH_PUBLIC_URL=https://bridge.example.com`, then create the owner account on its website at once.
3. Cloudflare Access (optional, for the website): make an Access application for `bridge.example.com` with your
   identity provider for people, and a second application on the same hostname with a **Bypass** policy for the
   paths `/mcp`, `/mcp/*`, `/solidworks/mcp*`, `/oauth/*`, `/.well-known/*`, `/v2/*`. Those paths have their own
   authentication (OAuth for AI apps, signed device proofs for computers) and are called by programs that cannot sign
   in to Access. Everything else (home page, pairing page) then needs Access and the KEVOS sign-in.
4. Do not use quick tunnels (`trycloudflare.com`): the address changes at every start and breaks every AI connector
   and every paired computer.

### The earlier setup (server on the SOLIDWORKS computer behind a tunnel)

Still works for one computer, but it needs a server running on that PC and a tunnel per PC. With KEVOS Bridge, keep
one gateway (A or B) for all computers and retire per-PC tunnels.

## Never

- Never leave a published gateway without its owner account. Until it exists, the gateway answers only its setup
  page to anyone not on its own machine (no MCP, no pairing, no data), and the first person to fill that page in
  becomes the owner.
- Never put a Companion or add-in endpoint on the internet: they have none. The only listener on a computer is the
  local pipe for that Windows user.
