# Bitcoin Hashrate Benchmark

**HashBench browser app and Windows desktop v1.2.0-beta.1**

> **DEVICE SAFETY:** Long-running tests can create sustained device load and heat; stop if your device gets hot or sluggish. Windows GPU benchmarking is experimental. All public scores are unverified.

> **Created by Andrew Miller** — building cross-platform apps and learning through hands-on projects.
>
> I hope this benchmark helps people compare device performance, learn about SHA-256, and explore how software works across platforms.
>
> **AI coding support:** Copilot Fusion

A local benchmark for comparing how devices perform SHA-256 double hashing. The Windows desktop app and standalone HashBench browser version are for learning and performance testing only. The Windows app can be published for x64 and ARM64; the browser version can run on compatible Windows, Android, and iOS browsers, including on ARM32 and ARM64 devices.

Version 1.2.0-beta.1 adds a browser-only public chat room with Cloudflare-hosted accounts and D1-backed messages. Chat is in beta and requires the updated Worker and D1 migration to be deployed before it can connect. The browser app also provides top navigation tabs and form fields that adapt to light or dark appearance, CPU benchmarking and optional experimental WebGPU double-SHA256 benchmarking; GPU shader output is checked against Web Crypto before a score is recorded. The Windows app has top-level tabs and updates text-box colors when appearance changes. CPU and GPU runs can continue until stopped manually. Use logical processors reported by the operating system or browser; Hyper-Threading is available only when the device and platform expose it. The Windows CPU benchmark initializes its input header consistently and checks for cancellation in small batches to reduce loop overhead while keeping stop requests responsive. Recent runs mark personal bests among matching saved configurations and can be copied as a local summary without publishing them. Both apps include timed RAM bandwidth and memory-latency tests; browser memory tests require developer unlock. Memory results stay local and do not appear on the CPU/GPU leaderboard.

## What this measures

Both versions repeatedly hash a synthetic 80-byte header with SHA-256 twice, similar to the hashing operation used in Bitcoin proof-of-work. The benchmark runs locally and never connects to the Bitcoin network or a mining pool, uses a wallet, or earns BTC. Sharing a result to the optional public leaderboard does send the selected benchmark and device details to its host. Real Bitcoin mining today requires specialized ASIC hardware.

## Run in a browser

Open [HashBench](./ChromebookHashrateBenchmark/index.html) in a recent browser. CPU mode uses Web Crypto and Web Workers; it is architecture-independent and can run on ARM32 and ARM64 devices with up to 64 workers. Experimental GPU mode uses WebGPU and requires a compatible browser/device in a secure context (HTTPS or localhost). It performs a synthetic Bitcoin-style hash workload only; it does not mine or connect to a network. The browser offers the same standard durations as Windows. Developer-unlocked browser memory bandwidth and randomized latency tests are experimental, use browser-specific implementations, and stay local. The last 10 runs are saved in the browser; use **Export CSV** to download them or **Clear history** to remove them. Recent scores compare only when benchmark, backend, worker count (for CPU), and working set (for memory) match. Click the app title to open developer settings; the server validates the code, and the unlock lasts only for the current visit. A page opened as a local file can use the public leaderboard and chat; both connect to the hosted Worker API over HTTPS. The page can display CPU and GPU leaderboard results. Chat is currently browser-only.

### Community chat

The Chat tab is a public room: anyone can read messages, but you need an account to post. Create an account with a unique 3–24 character display name and a password of at least 12 characters; no email address is requested. Messages are public and stored in Cloudflare D1. Do not post passwords, contact information, or other private content. Signed-in users can delete their own messages or delete their account and all its messages. A developer who verifies the server-side developer code can remove any message and is labeled **Developer** for that sign-in session. The page stores only the session token in local browser storage; it never stores the account password. In this beta, chat works only after the updated Cloudflare Worker and migration are deployed.

Both apps include a developer-settings unlock. Since v1.0.8, the code is checked with the HTTPS Worker endpoint; it is not saved locally or included in the shipped app. Unlocked controls include appearance, accent color, font size, custom run duration, custom CPU worker count, and separate browser bandwidth/latency working sets. The pay-or-ask request is informational, not payment verification; the app does not process payments. Earlier releases, including 1.0.7, already exposed their client-side code and cannot be made secret retroactively.

## Optional public leaderboard

The public leaderboard has separate CPU and GPU rankings, sorts results by hashes per second, shows a crown for the fastest entry in each backend and architecture category, and includes the device model, architecture, source app, backend, thread count when applicable, submission date, and unverified status. Stopped runs up to seven days can be submitted. Submitting is always opt-in; the app asks before publishing a completed run. There are no accounts or display names. Browser hardware detection is best-effort: browsers often hide CPU/GPU model and architecture, so review or edit the detected values before submitting. All public entries are unverified and can be inaccurate. Cloudflare sees request IPs for its approximate rate limiter; this app does not save IP addresses in the leaderboard database.

The service uses Cloudflare Workers and D1. The documented Workers Free plan includes 100,000 Worker requests per day; D1 Free includes 5 million rows read and 100,000 rows written per day, with 5 GB of total storage. Exceeding daily quotas can temporarily stop leaderboard queries or submissions. Submissions are limited to five per IP per minute, but Cloudflare's rate limiter is approximate and scoped to individual locations. See the [Workers pricing and limits](https://developers.cloudflare.com/workers/platform/pricing/) and [D1 pricing](https://developers.cloudflare.com/d1/platform/pricing/).

The D1 database for this deployment has been created and is configured in `wrangler.jsonc`. The deploy command applies pending migrations—including the chat account/session/message tables—before deploying the Worker. Before the first deployment, add a secret of 12–256 characters named `DEVELOPER_UNLOCK_CODE` to the Cloudflare Worker using the dashboard's **Settings → Variables and Secrets** page (or `npx wrangler secret put DEVELOPER_UNLOCK_CODE`). This secret unlocks advanced settings and grants a **Developer** badge only after server verification for the signed-in chat session. Choose a replacement code and do not put it in source control or chat. The unlock endpoint deliberately fails closed until the secret is configured. To deploy from your local terminal, install a current Node.js version, sign in with `npx wrangler login`, then run these commands from the repository root:

```sh
npm install
npm run deploy
```

For Cloudflare Workers Builds, connect this repository's `main` branch to a Worker and set its deploy command to `npm run deploy`. Every deployment applies pending D1 migrations before publishing the Worker. The deployment serves the browser benchmark and API together. Open its `workers.dev` URL to use the online board. In the Windows app, paste that URL into **Service URL**; it is saved locally on that PC. Public leaderboard data is visible to anyone, and the API accepts only unverified submissions.

Run the API checks locally with `npm run test:leaderboard`.

## Changelog

See [CHANGELOG.md](./CHANGELOG.md) for release notes.

## Compare results carefully

The browser CPU version uses Web Crypto and browser workers; its optional GPU mode uses WebGPU. The Windows CPU version uses .NET and the operating system's SHA-256 implementation; its optional GPU mode requires a hardware-accelerated Direct3D 12 adapter. CPU and GPU rankings are separate, and results from different backends are not directly comparable. Power mode, temperature, browser tabs, and other activity affect results. Use devices only with permission, and stop if they become too warm or sluggish.

## Run the desktop app on Windows

Install the .NET 10 SDK, then from this repository run:

```powershell
dotnet run --project .\BitcoinHashrateBenchmark\BitcoinHashrateBenchmark.csproj
```

The desktop app saves the last 10 runs to `%LOCALAPPDATA%\BitcoinHashrateBenchmark\history.json` and preferences to `%LOCALAPPDATA%\BitcoinHashrateBenchmark\settings.json`. Use **Copy latest** to copy a result summary locally, **Export CSV** to download history, or compare the latest result with the nearest compatible prior run. A personal-best marker compares only saved runs with matching benchmark settings. The two memory tests each accept an 8–256 MiB working-set setting in 8 MiB increments; bandwidth allocates two buffers of the selected size, while latency allocates a pointer chain and setup array of that size. Memory results are only stored locally.

To publish a self-contained, single-file Windows x64 app:

```powershell
dotnet publish .\BitcoinHashrateBenchmark\BitcoinHashrateBenchmark.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true
```

For native Windows ARM64:

```powershell
dotnet publish .\BitcoinHashrateBenchmark\BitcoinHashrateBenchmark.csproj -c Release -r win-arm64 --self-contained true /p:PublishSingleFile=true
```

For a smaller download, publish a single-file app that uses the installed .NET 10 Desktop Runtime:

```powershell
dotnet publish .\BitcoinHashrateBenchmark\BitcoinHashrateBenchmark.csproj -c Release -r win-x64 --self-contained false /p:PublishSingleFile=true
```

Use `win-arm64` in place of `win-x64` to publish the smaller ARM64 build. The self-contained apps are in `BitcoinHashrateBenchmark\bin\Release\net10.0-windows\<runtime>\publish`, where `<runtime>` is `win-x64` or `win-arm64`. Framework-dependent builds are much smaller but require the matching .NET 10 Desktop Runtime on the PC. The current .NET 10 Windows desktop project does not provide a native ARM32 target; use the browser version on ARM32 Windows devices with a compatible browser.
