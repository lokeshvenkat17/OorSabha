# Hosted Preview v0 (Render Free + Neon Free)

One public HTTPS address serves the API (`/api/v1`) and the resident web app (`/`), backed by Neon PostgreSQL 19. The Android APK talks to the same address. Sign-in uses only configured preview identities ([ADR 0010](../phase-0/adr/0010-hosted-preview-test-numbers.md)); only Narayanavanam and Nagari are published. **₹0: no card, no billing, no paid plan.** If any step asks for a payment method, stop and do not continue.

## What the free tiers mean for Villora (checked 16 Dec 2026)

| Service | Free allowance | Effect |
|---|---|---|
| [Render Free web service](https://render.com/docs/free) | 750 instance hours/month (enough for one service all month); spins down after 15 minutes without HTTP requests or WebSocket messages; waking takes about a minute; no persistent disk | First visit after a quiet spell is slow. Sign-in throttles and page cursors reset on wake (sessions do not: they are in PostgreSQL). WebSockets are supported for future chat |
| [Neon Free](https://neon.com/faqs/free-plan-limits-and-quotas) | No card; 1 GB storage and 100 compute hours per project per month; 5 GB egress; compute sleeps after 5 minutes and resumes in under a second; PostgreSQL 19 [supported](https://neon.com/docs/postgresql/postgres-compatibility) | The whole database is about 34 MB. Neon stops rather than bills when a free limit is reached |

Both are in Singapore, close to Andhra Pradesh. Preview data may be processed there; use only your own preview identities and synthetic shop data.

## 1. Neon (owner, about 5 minutes)

1. Sign up at [neon.com](https://neon.com) (GitHub sign-in as `lokeshvenkat17` is fine). Choose the **Free** plan.
2. Create a project: name `villora-preview`, **Postgres 19**, region **AWS Asia Pacific (Singapore)**. The major version cannot be changed later.
3. Open *Connect*, turn **off** "Connection pooling" (use the direct host), and copy the connection string. It looks like `postgresql://USER:PASSWORD@ep-xxxx.ap-southeast-1.aws.neon.tech/neondb?sslmode=require`.
4. Convert it to the form the API uses, keeping it only on your computer:
   `Host=ep-xxxx.ap-southeast-1.aws.neon.tech;Database=neondb;Username=USER;Password=PASSWORD;SSL Mode=Require`

## 2. Prepare the database from your Mac (release step)

Migrations never run automatically from the web service. Type the connection string without it appearing on screen or in shell history:

```sh
read -rs "NEON?Neon connection string (Npgsql form): " && export ConnectionStrings__Villora="$NEON"; echo
API=services/api/src/Villora.Api
dotnet run --project $API -- migrate
```

Load the LGD reference with the same files and commands as [importing](ap-geography/importing.md) (validate, dry-run, then `promote --expect-base none --expect-fingerprint <fingerprint> ...`). The raw files stay on your Mac; only the parsed reference goes to Neon, and the API publishes only the two pilot mandals.

Enroll each preview identity (the subject must match the Render configuration below):

```sh
dotnet run --project $API -- identity enroll --provider preview --subject owner --display-name "<your name>" \
  --operator "<your name>" --reason "Hosted preview owner"
```

Optional pilot shops and delivery partners (each also needs a preview number in Render):

```sh
dotnet run --project $API -- commerce add-seller --provider preview --subject seller-narayanavanam --display-name "<name>" \
  --shop-name "<shop>" --village 596289 --commission-bp 500 --operator "<your name>" --reason "Pilot shop"
dotnet run --project $API -- commerce add-agent --provider preview --subject agent-narayanavanam --display-name "<name>" \
  --mandal 5400 --operator "<your name>" --reason "Pilot delivery partner"
```

Finish with `unset ConnectionStrings__Villora NEON`.

## 3. Secrets to generate on your Mac

```sh
openssl rand -base64 32                                                   # Identity__TokenHashKey
python3 -c "import secrets; print(secrets.randbelow(9*10**7) + 10**7)"    # one 8-digit code per preview number
```

Choose a preview number per person, for example `+919000000001`. It receives no SMS, so it does not have to be a real phone. The API refuses to start with a weak code (repeated or sequential digits), a duplicate number or subject, or no numbers. Keep codes in a password manager, not in chat, notes in the repository or screenshots.

## 4. Render (owner, about 10 minutes)

1. Sign up at [render.com](https://render.com) with GitHub as **`lokeshvenkat17`** (not a company account). Allow access to the `Villora` repository only.
2. *New → Blueprint*, pick `lokeshvenkat17/Villora`, branch `main`. Render reads [`render.yaml`](../../render.yaml): one **Free** Docker web service `villora-preview` in Singapore.
3. When asked for the `sync: false` values, enter:
   - `ConnectionStrings__Villora`: the Npgsql string from step 1;
   - `Identity__TokenHashKey`: the `openssl` output;
   - `Identity__HostedPreview__Numbers__0__Phone`, `..._Code`, `..._Subject`: your number, code and `owner`.
   For more people add `Numbers__1__...`, `Numbers__2__...` under *Environment* (1–50 numbers).
4. Create. The first build takes several minutes. Auto-deploy is off: deploy new commits with *Manual Deploy* after running any new migration (step 2).
5. Check `https://<service>.onrender.com/api/v1/health/ready` returns `{"status":"ready"}`, then open the site, choose Narayanavanam or Nagari and sign in under *More → Sign in*.

If Render asks for a card for the Free plan, stop there and tell me.

## 5. Android APK for the hosted address

After [release signing](android-apk.md#release-signing) is set up once:

```sh
gh workflow run android-apk.yml --ref main -f api_base_url=https://<service>.onrender.com
```

Download the `villora-preview-apk` artifact and install it as described in [android-apk.md](android-apk.md#install-on-your-phone).

## Operating rules

- Keep Render and Neon dashboard access to yourself: anyone who can read the environment can sign in as the preview identities.
- To remove someone: delete their `Numbers__n__*` entries and run `identity disable --user <id>` against Neon; their sessions end on the next request.
- Rotating `Identity__TokenHashKey` signs everyone out.
- This is a closed preview, not public registration or a production service.
