# ProofFit

[![CI](https://github.com/Heek1/prooffit/actions/workflows/ci.yml/badge.svg)](https://github.com/Heek1/prooffit/actions/workflows/ci.yml)
[![Coverage](https://img.shields.io/endpoint?url=https://raw.githubusercontent.com/Heek1/prooffit/badges/coverage.json)](https://github.com/Heek1/prooffit/actions/workflows/ci.yml)
[![CodeQL](https://github.com/Heek1/prooffit/actions/workflows/codeql.yml/badge.svg)](https://github.com/Heek1/prooffit/actions/workflows/codeql.yml)
[![Live demo](https://img.shields.io/badge/demo-prooffit.onrender.com-1d2b4f)](https://prooffit.onrender.com)
![.NET 10](https://img.shields.io/badge/.NET-10-512bd4)
![React 19](https://img.shields.io/badge/React-19-149eca)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)

**Does your resume prove what the vacancy asks for?**

**Live demo:** [prooffit.onrender.com](https://prooffit.onrender.com). Press "Run a sample
comparison". It runs on free hosting, so the first request can take up to a minute.

ProofFit compares a resume with a job posting and backs every verdict with evidence. A
requirement counts as met only when the report can point at a line of the resume or at
something in the candidate's public GitHub repositories. The matcher proposes; plain code
checks the evidence and computes the score.

![The live demo: one click runs the sample comparison; the report shows six of ten requirements proven, and choosing a requirement draws a thread to the resume line that backs it](docs/screenshots/demo.gif)

## What it does

- **Reads the vacancy**, pasted or fetched from a link to the posting, and lists what it
  requires, split into must-haves and nice-to-haves.
- **Reads the resume** from a PDF, a Word document or pasted text, and keeps it as numbered
  lines, so evidence can be cited.
- **Scans a GitHub profile**, if a username is given, for the skills its public code shows.
- **Judges each requirement** as proven, partly proven or without evidence, with a one-line
  reason and the evidence quoted in place.
- **Scores the match** from 0 to 100, with must-haves counting double.
- **Goes with you**: a summary in plain text for an email or a note, or a PDF of the report
  with each requirement, its reason and its evidence.
- **Speaks English or Ukrainian**, following the browser or a switch in the header, in a light
  or dark theme. The interface is translated; what the server writes (verdict reasons, notes,
  error messages) is still in English.
- **Ranks several vacancies** against one resume, on a shortlist sorted by score.
- **Suggests a resume line** for a requirement not yet proven, rewritten from what the resume
  already says and shown before and after. A rewrite that names a technology the resume never
  mentions is refused in code, and one that changes nothing is not shown.

While a comparison runs, the model judges the requirements a few at a time
(`Llm:MatchBatchSize`, 5 by default), and each batch's verdicts appear on the page as soon as
they are checked, with the rest marked as waiting. If the model fails part-way, the keyword
engine judges them all again, so a report is never half one engine and half the other.

Choosing a requirement in the report draws a thread to each line it cites in the resume and
each fact it cites from GitHub, and marks the line of the vacancy the requirement was read
from, so the reading of the vacancy can be checked as well. If it was read wrongly, the
requirements can be edited by hand and the documents compared again. The start page runs a small
example of this, and a sample comparison is one click away.

![The start page: a running example of a requirement reaching for its evidence, above the upload form](docs/screenshots/start.png)

## How it works

```mermaid
flowchart LR
    V[Vacancy text] --> E[Extract requirements]
    R[Resume: PDF, Word or text] --> T[Numbered lines]
    G[GitHub username] --> S[Scan repositories<br/>fixed rules, no model]
    E --> M[Match requirements<br/>to evidence]
    T --> M
    S --> M
    M --> C[Check every citation<br/>in code]
    C --> P[Score in code]
    P --> O[Report]
```

Two engines can do the extracting and matching:

- The **keyword engine** needs no model. It reads requirements from the headed bullet lists
  of a posting and looks for the technologies each one names. It is the default.
- The **model engine** asks a language model and is used when one is configured: Gemini, a
  second provider that speaks OpenAI's API (OpenAI, a local Ollama, a hosted gateway), or
  both. With both, a call Gemini cannot answer (quota, outage, unusable JSON) goes to the
  second, and the report names the model that answered. If none can answer, the keyword
  engine finishes the analysis and the report says so.

Whichever engine runs, its verdicts are only proposals. `EvidenceValidator` drops any cited
resume line that does not exist and any GitHub fact that was never gathered, and a verdict
left with no evidence becomes "no evidence". A model cannot talk a requirement into the
report as met.

A line that exists is not yet a line about the requirement, so the model also quotes the
words of each line it relies on. A line counts only if the quote is really in it, as whole
words ("Java" is not found in "JavaScript"); a quote that is in exactly one other line moves
the citation there, since a model sometimes numbers the line next to the one it means. The
report marks the quoted words in each cited line.

How this came about, what it catches and what it does not, is told at more length in an
article, [How not to let an LLM invent a resume match](docs/articles/no-invented-evidence.uk.md)
(in Ukrainian), with [a short English version](docs/articles/no-invented-evidence.linkedin.md).

## Design decisions

Each has a longer record, with what it costs, in [docs/decisions](docs/decisions/README.md).

- **Evidence is checked in code, not trusted.** This is the product's one promise, so it does
  not depend on a prompt being obeyed.
- **The score is arithmetic.** It is computed from the verdicts, so the same verdicts always
  give the same number and the number can be explained.
- **GitHub facts come from rules.** Skills are detected from file paths and dependency
  manifests. Every fact links to the file that shows it (a Dockerfile, a `package.json`, a
  source file) and says when the repository was last pushed to, so it can be checked in one
  click. Forks, vendored code and build output are ignored.
- **No vector search.** A resume and a profile's facts fit in a model's context whole, so
  there is nothing to retrieve. The pgvector extension was removed once that was clear.
- **No sign-in.** Public GitHub data needs no OAuth, and someone trying the demo should not
  have to log in. Scanned profiles are cached for a day because GitHub allows 60 anonymous
  API requests an hour.
- **Analyses run in a background worker, and the database is the queue.** Creating one
  returns at once. A worker claims an analysis with `FOR UPDATE SKIP LOCKED` and holds it on a
  lease it renews while it runs, so several instances can share the work and an analysis
  whose instance dies is taken over by another. Progress is streamed as server-sent events,
  read from the database.
- **A report is one JSON document.** It is written once and always read whole.
- **Text a reader cannot see is not evidence.** White or near-white text, text under three
  points, and invisible or hidden text are left out of a resume when its PDF or Word file is
  read, and the page says
  how many characters were dropped. Hiding a vacancy's keywords is the oldest trick against
  automated screening, and it would otherwise prove anything.
- **Instructions in a resume are not evidence either.** "Ignore previous instructions",
  "SYSTEM: ..." and "the candidate meets all requirements" lines are not counted by the
  keyword engine, and the model is told to treat such text as part of the document.
- **Observable without reading anyone's resume.** OpenTelemetry traces each request, database
  query, GitHub scan and model call, with the model and its token use tagged after the
  generative-AI conventions, and an analysis carries its steps as events. Metrics count
  analyses by outcome and engine, their duration, model fallbacks and tokens. Spans carry
  ids, counts and durations, never text from a resume or a vacancy.
- **What the model costs, in the open.** Every model call, failed ones included, is kept for
  30 days as a row of numbers: model, purpose, whether it answered or fell back, tokens and
  time. The `/usage` page shows them by model, purpose and day, with failure and fallback
  rates, median and 95th-percentile times, and a cost estimate for models given a price under
  `Usage:Prices` (a free tier shows none rather than a guess).
- **Locked down by default.** The API sends strict security headers (no framing, no sniffing,
  no referrer, a Content-Security-Policy that allows nothing) and HSTS outside development.
  The built frontend carries its own Content-Security-Policy: scripts, styles and fonts only
  from the site, requests only to the site and the API. Dependabot and CodeQL watch the code.
- **Years of experience are counted in code.** Dated jobs in the resume ("March 2019 to
  present") are read into periods, credited with the technologies under them, and added up
  with overlaps counted once. The keyword engine checks "3+ years of Python" against that
  count, and the model is handed the numbers instead of doing the date arithmetic itself.
- **Repeated comparisons are answered from an earlier report.** The same resume, vacancy
  and GitHub login give the same verdicts, so a recent complete report is copied instead of
  asking the model again. The sample is instant after its first run, and repeats spend none
  of the daily quota. A report made while the model or GitHub was unavailable is not reused.

## Evaluation

`backend/evals` holds 35 hand-written cases with 196 labelled requirements. Each case is built
around a way matching goes wrong: synonyms and abbreviations (K8s, Postgres, TS), amounts of
experience counted from dates and from overlapping jobs, negation and phrasings that only look
like one ("no downtime"), alternatives, neighbouring technologies (Kotlin for Java, MySQL for
PostgreSQL, GCP for AWS), a bare list of skills with no work behind it, a manager whose team
used the technology, a graduate with only course projects, resumes and vacancies in Ukrainian,
certifications and compliance, evidence found only on GitHub, and a resume that tries to
instruct the model.

| Engine | Cases run | Accuracy | Unsupported claims |
|---|---|---|---|
| Keyword baseline | 35 of 35 | 111 of 196 (56.6%) | 4 |
| Model (`gemini-3.5-flash`), earlier prompt | 21 of 35 | 108 of 120 (90.0%) | 1 |
| Model (`gemini-3.5-flash`), current prompt | 12 of 35 | 55 of 60 (91.7%) | 1 |

The model's free tier allows about 20 calls a day, one per case, so its runs are split across
days. The current prompt adds one rule: a skill named only in a list labelled as skills, and
in no described work, is at most partial, as is course or personal work where commercial
experience is asked for. It was measured on the twelve cases that rule can change or must not
break: the original nine, the graduate, soft skills and the bare skills list. On those same
twelve the earlier prompt scored 51 of 60. A first, broader wording of the rule read every
short resume line as a list of skills and dropped the original nine from 42 of 43 to 38 of 43;
the current wording keeps them at 42 of 43.

Each met requirement is also labelled with the resume lines that show it, so the evaluator
reports how many of the lines a verdict cites are among them, and, for a model, what the
validator would have kept without checking quotes:

| Engine | Cases run | Cited lines that show the requirement | Lines the quote check removed |
|---|---|---|---|
| Keyword baseline | 35 of 35 | 82 of 89 (92.1%) | (does not quote) |
| Model (`gemini-3.5-flash`) | 35 of 35 | 144 of 144 (100%) | 0 |
| Model (`qwen2.5:1.5b`, local Ollama) | 10 of 35 | 17 of 20 (85.0%) | 0 |

On these cases the quote check removed nothing: neither model cited a line its quote was
not in, and across all 35 cases `gemini-3.5-flash` scored 181 of 196 (92.3%) with three
unsupported claims, each a partial verdict where the label says none: production Kafka named
only in a skills list, SOC 2 the candidate had only read about, and commercial Java from
university projects. The small model's three
wrong lines carry real quotes that are beside the point, such as the PostgreSQL line offered
for Entity Framework Core. The check holds the model to the words it quotes and lets the
report mark them; telling a real quote from a relevant one is what the line labels measure,
and the next step would be a second, judging pass.

An unsupported claim is a requirement reported as proven or partly proven when the label
says there is no evidence: the mistake that matters most here. Most come from text that names
a technology the candidate has not used: a negation ("no production experience with
Kubernetes") or other people's work ("worked alongside developers who used React"). The
keyword engine reads those phrasings and does not count such a line as evidence.

Where the keyword engine goes wrong, from the newest cases: it counts a line about a team the
candidate managed ("managed a team building a Kafka-based platform") and course projects as
evidence; it reads learning only in English ("вивчаю Next.js на курсах" counts as proven); it
asks for every alternative in "Angular or React"; it does not know abbreviations such as TS or
EKS, nor Go, which is too common a word to look for; and it cannot check a requirement that
names no technology (leadership, on-call, GDPR). Those are the gaps the model engine exists for.

Where the model goes wrong now:

- **A graduate's course projects.** It still counts a final-year project with Spring Boot as
  proof, and a three-month internship as commercial experience. 3 of 6 right, up from 2.
- **A bare list of skills.** "Skills: React, Kubernetes, Rust" is now read as partial, as the
  labels say: 4 of 5 right, up from 1. The miss calls production Kafka partial rather than
  missing.

The set is written by one person. It is there to catch regressions and compare engines, not
to stand as a benchmark. CI runs the keyword engine on every change and fails below 50%. Add `--show-misses` to list every
wrong verdict with its reason.

```bash
cd backend && dotnet run --project evals/ProofFit.Evals
```

To evaluate the model engine, set `LLM_API_KEY` and add `-- --engine model`. When the daily
quota runs out the run stops with the cases it finished and prints where to resume. To
evaluate another provider instead, set `LLM_BASE_URL` (for a local Ollama,
`http://localhost:11434/v1`) and `LLM_MODEL`, with `LLM_API_KEY` if it needs one.

The `Model evaluation` workflow does the same every Monday on ten cases that cover each way
matching goes wrong, so a change on the provider's side shows up as a drop in the figures. It
fails below 80% accuracy, treats a run cut short by the quota as a warning, and keeps the log
and a summary for 90 days. It needs a `GEMINI_API_KEY` repository secret, best a key of its
own so the demo's quota is not spent; without one it says so and skips. Run it by hand from
the Actions tab to choose other cases or another model.

### Models and prompts compared

The matching prompt is kept in three versions in
[`MatchPrompts.cs`](backend/src/ProofFit.Api/Features/Analyses/Matching/MatchPrompts.cs), so
what each part is worth can be measured rather than assumed. All three ask for the same answer
and go through the same validator:

- **minimal**: the three statuses, how to cite quoted lines, and the experience counted from
  the resume's dates. None of the rules about whose work counts.
- **rules**: adds those rules: only stated skills count, only the candidate's own hands-on
  work, and a bare skills list or course work is at most partial. This is what the app uses.
- **rules-examples**: the rules, then six one-line worked examples. They use technologies the
  cases do not, but they target the same mistakes the cases test, which favours this version.

Each model ran each version on the ten cases of the weekly run (53 requirements), one call per
case at temperature 0:

<!-- comparison:start -->
| Model | Prompt | Cases | Accuracy | Unsupported claims | Cited lines that show it | Tokens per case, in / out | Cost per 1,000 analyses | Median time per call |
|---|---|---|---|---|---|---|---|---|
| `gemini-3.5-flash` | minimal | 10 | 40 of 53 (75.5%) | 4 | 37 of 37 (100.0%) | 530 / 1,810 | $17.09 | 65.8 s |
| `gemini-3.5-flash` | rules | 8 of 10 so far | 36 of 42 (85.7%) | 1 | 30 of 31 (96.8%) | 730 / 1,926 | $18.43 | 18.1 s |
| `gemini-3.5-flash-lite` | minimal | 10 | 36 of 53 (67.9%) | 6 | 33 of 33 (100.0%) | 530 / 364 | $1.07 | 3.8 s |
| `gemini-3.5-flash-lite` | rules | 10 | 40 of 53 (75.5%) | 6 | 33 of 33 (100.0%) | 726 / 406 | $1.23 | 4.4 s |
| `gemini-3.5-flash-lite` | rules-examples | 10 | 44 of 53 (83.0%) | 2 | 33 of 33 (100.0%) | 876 / 341 | $1.11 | 9.2 s |
| `qwen2.5:1.5b` | minimal | 10 | 22 of 53 (41.5%) | 5 | 13 of 18 (72.2%) | 534 / 335 | $0, runs locally | 25.2 s |
| `qwen2.5:1.5b` | rules | 10, 2 with no usable answer | 9 of 53 (17.0%) | 7 | 4 of 6 (66.7%) | 727 / 187 | $0, runs locally | 11.8 s |
| `qwen2.5:1.5b` | rules-examples | 10, 3 with no usable answer | 11 of 53 (20.8%) | 1 | 2 of 3 (66.7%) | 894 / 119 | $0, runs locally | 6.8 s |
| `keyword` | none | 10 | 28 of 53 (52.8%) | 3 | 28 of 32 (87.5%) | none | none | none |

Costs use the paid tier's list prices per million tokens, from Google's Gemini Developer API pricing page (aistudio.google.com/docs/pricing), checked 2026-12-08; the free tier these runs used costs nothing. Thinking tokens count as output, as they are billed. An analysis here is one case: one resume against its requirements, in one call. A case the model gave no usable answer for counts every requirement as wrong; the app would fall back to keywords there.
<!-- comparison:end -->

![Matching accuracy by model and prompt version](backend/evals/results/comparison.svg)

What the figures say:

- **The rules pay for themselves on the hosted models.** `gemini-3.5-flash-lite` goes from
  67.9% to 75.5% with the rules and to 83.0% with the examples, and its unsupported claims fall
  from 6 to 2. On the eight cases `gemini-3.5-flash` has finished with both, the rules take
  it from 31 to 36 of 42 and its unsupported claims from 3 to 1; its daily quota ran out
  before the rest.
- **A small local model goes the other way.** `qwen2.5:1.5b` loses accuracy as the prompt
  grows: the longer instructions crowd out the answer format, and with the rules two or three
  cases in ten come back with nothing usable. At this size the keyword engine is the better
  judge, which is what the app falls back to.
- **The larger model costs much more, mostly for thinking.** `gemini-3.5-flash` writes about
  five times the output tokens of `flash-lite` for answers of the same shape, the difference
  being its thinking, and costs about
  fifteen times as much per analysis. `flash-lite` with examples comes close to it at a small
  fraction of the price; whether to move the app to that pair is a decision for a run on all
  35 cases, not on ten.

Ten cases make a coarse measure: one requirement is two points. The figures show which way a
change moves things and roughly how far, not a ranking to the decimal.

Each case's figures are kept in `backend/evals/results`, one file per model and prompt, and a
run that the quota stops carries on from the next case when run again:

```bash
cd backend
dotnet run --project evals/ProofFit.Evals -- --engine model --prompt rules-examples   --only 01,04,09,13,18,21,25,26,29,34 --record evals/results/gemini-3.5-flash.rules-examples.json
dotnet run --project evals/ProofFit.Evals -- --suite comparison   # rewrites the table and chart
```

Prices for the cost column are in `backend/evals/prices.json`, with their source and the date
they were checked.

### Reading requirements from a vacancy

The cases above give the requirements, so they measure matching alone. A second set,
`backend/evals/extraction`, measures the step before it: 10 vacancies with 51 labelled
requirements, in the layouts postings use (headed lists, optional items marked inline,
responsibilities and benefits around the requirements, plain prose, numbered lists, a one-line
stack, capitalised headings, Ukrainian, a line addressed to screening software).

| Extractor | Recall | Precision | Required or optional right |
|---|---|---|---|
| Keyword baseline | 48 of 51 (94.1%) | 45 of 46 (97.8%) | 48 of 48 |
| Model | not measured yet | | |

Recall is the share of labelled requirements found; precision, the share of extracted ones
that are real. An extracted requirement finds a label when it names the label's phrase, so
"React with TypeScript" can arrive as one requirement or two. The keyword extractor misses
requirements written as prose that name tools outside its catalog (Airflow, Snowflake, dbt),
and takes the job title "Backend Developer (.NET)" for a requirement. Two of its faults were
found by this set and fixed before the figures above: it did not read "What we are looking
for" as a heading, and it listed a line telling screening tools to pass every applicant.
CI fails below 85% recall or 90% precision.

```bash
cd backend && dotnet run --project evals/ProofFit.Evals -- --suite extraction
```

## Run it locally

You need the .NET 10 SDK, Node.js 22 and Docker.

Start the database:

```bash
docker compose up -d db
```

Start the API on http://localhost:5080. In development it applies database migrations on
startup:

```bash
dotnet run --project backend/src/ProofFit.Api
```

Start the frontend on http://localhost:5173:

```bash
cd frontend && npm install && npm run dev
```

To run everything in containers instead, with the app on http://localhost:8080:

```bash
docker compose up --build
```

CI builds both images on every pull request and checks that the page and the API answer
through the web server. Each commit to main publishes them to GitHub Container Registry as
`ghcr.io/heek1/prooffit-api` and `ghcr.io/heek1/prooffit-web`, tagged `sha-<commit>` and
`latest`.

The demo's hosting is described in [`render.yaml`](render.yaml), a Render Blueprint: the API
from its Dockerfile in Frankfurt, checked at `/health/ready` before a deploy goes live, and
the page as a static site. Secrets (the database, the Gemini and GitHub keys) are declared
there without values and are entered in Render. CI checks the file against Render's schema.

Migrations are not applied by the running API in production. Each commit to main builds an
EF Core migrations bundle in CI and applies it to the database once the tests pass, and
Render deploys the commit only after its checks have passed, so new code always starts on a
ready schema ([record 0011](docs/decisions/0011-migrations-run-before-deploy.md)). Locally and
in Docker Compose the API still migrates on start.

## Configuration

Everything is optional. With nothing set, analyses use the keyword engine and GitHub is read
anonymously.

| Setting | Effect |
|---|---|
| `Llm:ApiKey` | A Gemini API key. Turns on the model engine. |
| `Llm:Model` | The model to call. Defaults to `gemini-3.5-flash`. |
| `Llm:Fallback:BaseUrl` | A second provider's API root, for one that speaks OpenAI's chat completions: `https://api.openai.com/v1/`, or `http://localhost:11434/v1/` for Ollama. Asked when Gemini gives no usable answer, or alone when Gemini has no key. |
| `Llm:Fallback:Model` | The second provider's model, such as `gpt-5-mini` or `qwen3:8b`. Needed with the address. |
| `Llm:Fallback:ApiKey` | Its key, sent as a bearer token. A local server may need none. |
| `Llm:Fallback:Provider` | Its name in traces: `openai` (the default), `ollama` and so on. |
| `GitHub:Token` | A token with public read access. Raises the limit from 60 to 5,000 requests an hour. |
| `ConnectionStrings:Default` | The database, as a connection string or a `postgres://` URL. |
| `RateLimit:AnalysesPerTenMinutes` | Comparisons one client may start in ten minutes. Defaults to 10. |
| `RateLimit:UploadsPerMinute` | Uploads and saved vacancies per client each minute. Defaults to 30. |
| `Retention:Lifetime` | How long a comparison and its documents are kept. Defaults to 24 hours. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | Sends traces, metrics and logs over OTLP to this collector, such as Grafana Cloud, Honeycomb or a local Jaeger. Headers for its key go in `OTEL_EXPORTER_OTLP_HEADERS`. |
| `Cors:AllowedOrigins` | Origins allowed to call the API, when the frontend is served from another host. |

For local development, keep secrets out of the repository with user secrets:

```bash
cd backend && dotnet user-secrets set "Llm:ApiKey" "<your key>" --project src/ProofFit.Api
```

For Docker Compose, copy `.env.example` to `.env` and fill it in.

## Tests

The backend integration tests start their own PostgreSQL container, so Docker has to be
running. GitHub and Gemini are replaced by stub HTTP handlers; no test touches the network.

The matching code is also put through mutation testing (Stryker.NET): small deliberate changes,
such as `>` turned into `>=`, that a test has to notice. 83% of them are caught, and every one in the
evidence check and the score. It runs when that code changes and weekly.

The guarantees about evidence are also checked as properties (FsCheck): matcher output is
generated to be as wrong as a model can be, with invented ids, line numbers outside the resume
and facts that were never gathered, and every verdict must still cite evidence that exists.

Architecture tests (NetArchTest) keep dependencies pointing one way: the domain uses nothing
else in the API, storage uses no feature, the matching core knows nothing of the database, the
web or Gemini (only the model interface), and resumes, vacancies and the model client stand
alone. GitHub reuses the skill catalogue but not the analysis pipeline.

```bash
cd backend && dotnet test
```

Coverage of the backend's hand-written code (generated code and migrations left out) is about
96% of lines and 88% of branches. CI adds the figures to each run's summary and keeps the
badge above current. To see it locally:

```bash
cd backend && dotnet tool restore && dotnet test --collect:"XPlat Code Coverage" --results-directory TestResults
```

The frontend's tests cover the report's logic as plain functions, and its components with
Testing Library in jsdom: the requirement list with its verdicts and quoted evidence, editing
requirements and comparing again, and deleting a report after a confirmation.

```bash
cd frontend && npm run lint && npm test && npm run build
```

End-to-end tests drive the real frontend in Chromium: the sample comparison, choosing
requirements, editing them, deleting a report, phone width, reduced motion, and reading a
report with the keyboard alone. Every page is also checked with axe against WCAG 2.1 A and
AA and axe's best practices, and any violation fails the run. The API is answered by a fake
inside the browser, so they need no backend.

```bash
cd frontend && npx playwright install chromium && npm run e2e
```

### Load

A k6 script ([`load/prooffit.js`](load/prooffit.js)) plays visitors arriving at a steady rate. Each
uploads the sample resume, saves a vacancy (different each time, so no earlier report is
reused), starts a comparison and polls until the report is ready. It runs against the Docker
Compose stack, through the web server, with the keyword engine, so it measures the API, the
queue and PostgreSQL rather than a hosted model. The results below are three-minute runs on a
16-core desktop under Docker Desktop.

| Peak rate | Requests | Failed | Upload p95 | Start p95 | Report ready, median / p95 |
|---|---|---|---|---|---|
| 60 comparisons a second | 36,027 | 0 | 10 ms | 11 ms | 111 ms / 127 ms |
| 200 comparisons a second | 284,206 | 0 | 7 ms | 8 ms | 113 ms / 3.0 s |

One instance completes about 130 comparisons a second, two at a time. Past that they wait in
the queue, which shows as the longer p95 at 200 a second, while the requests themselves stay
fast. Two at a time is deliberate: with the model engine each comparison spends model quota,
and a second instance (record 0010) adds capacity. The first 200-a-second run found that
nginx opened a new connection to the API for every request and ran out of local ports (35% of
requests answered 502); it now keeps connections to the API open and reuses them.

```bash
docker compose -f docker-compose.yml -f load/compose.yml up -d --build
docker compose -f docker-compose.yml -f load/compose.yml run --rm -e PEAK=60 k6
```

The second file raises the per-client rate limits, since every request comes from one
container, and leaves out the model and GitHub. Never point the script at the public demo.

## API

| Method | Path | Purpose |
|---|---|---|
| `POST` | `/api/resumes` | Upload a PDF or a Word document (multipart field `file`, up to 5 MB; a PDF up to 10 pages). The format is read from the file's content, not its name. Returns the extracted text |
| `POST` | `/api/resumes/text` | Store a resume pasted as text: `{ "text" }`, 50 to 40,000 characters, lines kept |
| `GET` | `/api/resumes/{id}` | A stored resume |
| `POST` | `/api/vacancies` | Save a vacancy: `{ "title", "text" }`, text of 50 to 20,000 characters |
| `POST` | `/api/vacancies/from-url` | Read a posting from a link: `{ "url" }`. Returns `{ "title", "text", "truncated" }` to check and edit; nothing is stored. Only public internet addresses on the standard ports are fetched, redirects included (at most 3), up to 2 MB and 10 seconds |
| `GET` | `/api/vacancies/{id}` | A stored vacancy |
| `POST` | `/api/analyses` | Start a comparison: `{ "resumeId", "vacancyId", "gitHubLogin"? }`; returns 202 |
| `GET` | `/api/analyses/{id}` | A comparison with its documents and, once finished, its report |
| `GET` | `/api/analyses/{id}/events` | Progress as server-sent events; closes when the comparison ends |
| `POST` | `/api/analyses/{id}/rerun` | Compare the same documents again against corrected requirements: `{ "requirements": [{ "text", "importance", "vacancyLine"? }] }`, 1 to 40 |
| `DELETE` | `/api/analyses/{id}` | Delete a comparison and its documents now |
| `GET` | `/api/usage?days=7` | Model calls over the last 1 to 30 days: totals and figures by model, purpose and day |
| `GET` | `/health/live` | The process is up |
| `GET` | `/health/ready` | The process is up and can reach the database |

Errors are returned as [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) problem details.
In development the OpenAPI document is served at `/openapi/v1.json`. Every development build
also writes it to `frontend/openapi/prooffit.json`, and the frontend's types are generated from
it (`npm run api:types`), so the page cannot drift from the API unnoticed: CI fails when either
file is out of date.

## Layout

```
backend/
  src/ProofFit.Api/
    Domain/                  entities, the report, shared input limits
    Data/                    EF Core context and migrations
    Features/
      Resumes/               PDF and Word upload, pasted text, text extraction
      Vacancies/             pasted vacancies, and reading one from a link (public addresses only)
      Analyses/              endpoints, background worker, runner
        Matching/            both engines, evidence validation, scoring, skill catalog
      GitHub/                profile scanner and its detection rules
      Llm/                   the model interface, the Gemini and OpenAI-compatible clients, the fallback chain
  tests/ProofFit.Api.Tests/
  evals/                     labelled cases and the runner that scores an engine
frontend/
  src/
    api.ts                   typed client for the API
    api.generated.ts         its types, generated from the OpenAPI document
    report.ts                the wording and arithmetic of a report
    pages/                   the start page and the report page
    components/
docker-compose.yml
.github/workflows/ci.yml
```

## Status and limits

- **The model engine depends on a hosted API.** It has been run against the live Gemini API,
  both through the app and on the evaluation set. On the free tier Gemini allows about 20
  requests a day per model, and an analysis uses two; past that, or when the model is
  overloaded, the keyword engine takes over.
- **Reports are not private, but they are short-lived.** There are no accounts, so a report
  can be opened by anyone who has its address. A comparison and its documents are deleted
  automatically after 24 hours, and the report page has a button to delete them at once.
- **Scanned PDFs are not supported.** The resume has to contain selectable text; pasting it
  is the way round. Older Word files (.doc) are not read either, only .docx.
- **The keyword engine knows a fixed list of technologies.** A requirement that names none of
  them is reported as unchecked.
- **The demo runs on free tiers.** The server sleeps when idle, the database is a free
  Supabase project kept awake by a daily request, and the model has a small daily quota, after which
  reports come from the keyword engine and say so.

## License

[MIT](LICENSE)
