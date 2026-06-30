# ComfyStudio — CLAUDE.md

## Overview

C# CLI tool for interactive image generation via ComfyUI. Enter a prompt, pick a workflow, generate images in a loop. Connects to ComfyUI server with optional Cloudflare Access auth.

## Build & Run

```bash
# Build
dotnet build

# Run (uses COMFYUI_API_URL env or first arg)
dotnet run -- https://comfyui.ol1n.com

# Or set env vars
export COMFYUI_API_URL=https://comfyui.ol1n.com
export CF_ACCESS_CLIENT_ID=...
export CF_ACCESS_CLIENT_SECRET=...
dotnet run
```

Output images saved to session-specific directory (printed at startup).

## Project Structure

```
ComfyStudio.csproj
Program.cs          # Entry point: prompt loop, session management
ComfyClient.cs      # HTTP client for ComfyUI API
Session.cs          # Session state (output dir, workflow selection)
workflows/          # JSON workflow templates
```

## ComfyUI API Used

- `POST /prompt` — submit workflow with injected prompt
- `GET /history/{id}` — poll for result
- `GET /view?filename=...` — download output image

## Cloudflare Access

If CF env vars are set, all requests include `CF-Access-Client-Id` and `CF-Access-Client-Secret` headers. Without them, server must be publicly accessible.
