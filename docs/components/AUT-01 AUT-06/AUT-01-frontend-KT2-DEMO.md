# KT2 — demonstration of the AUT-01 frontend (drafts list and creation)

Scope: the drafts page and its data access layer. The commands run from the repository root with Node.js 22.12 or later.

## Preparation

```powershell
cd frontend
npm ci
```

Sign-in uses the real backend and cookie session, so the API and the local identity database must run as described in [DEVELOPMENT.md](../../DEVELOPMENT.md) (`docker compose up -d db`, then `dotnet run --project backend/Platform.Api --urls http://localhost:5080`). The automated checks below need neither the API nor Docker.

## Automated checks

```powershell
cd frontend
npm run build
npm test
```

Scenario groups (each can be run alone):

```powershell
npx vitest run src/api/httpDraftsGateway.test.ts src/api/httpDraftsGatewayCsrf.test.ts
npx vitest run src/components/drafts/CreateDraftForm.test.tsx
npx vitest run src/__tests__/DraftsPage.test.tsx
npx vitest run src/__tests__/DraftsPageDemo.test.tsx
npx vitest run src/__tests__/DraftsRoute.test.tsx
```

- **Data access layer:** the create request goes through the shared session request with `{ labId, title, goal, type }`; ID, owner and status are server-assigned. `401`, `403`, `400`, `422`, `409`, `503` and network failures become local messages without reading server text, and malformed lists/drafts are rejected.
- **Form and page:** validation, disabled button while sending, one request on double click, `401`, `403`, `422` keep the entered values, list reloads after create, load error with retry.
- **Demo and source selection:** the demo notice stays visible and never claims that a draft was saved, no request is sent in demo mode, `VITE_DRAFTS_API=true` loads and creates through the shared request and reloads the list.

## Demonstration in the browser

```powershell
cd frontend
npm run dev
```

1. Sign in with a development account and open `http://127.0.0.1:5173/drafts`.
2. Show the demo notice, then open **Novi nacrt** and submit an empty title. The error message appears and nothing is created.
3. Enter a title, a goal and a type and submit. The draft appears in the list, the form closes.
4. Open the draft. Its title, goal and type are shown.
5. Reload the page. The list is empty again, which the notice announces.

Server mode (requires a signed-in author and an existing laboratory that the author may use):

```powershell
$env:VITE_DRAFTS_API = "true"
npm run dev
```

The page then has no demo notice. Open the create form, search for a laboratory and select one before submitting. The picker uses `GET /api/laboratories/search`; the page loads the list with `GET /api/authoring/drafts` and creates drafts with `POST /api/authoring/drafts` using `{ labId, title, goal, type }`, the session cookie and CSRF token. Authoring checks the selected laboratory and the caller's rights again. If LAB search or Authoring is unavailable, the page shows an error rather than submitting without a laboratory.

## Evidence of this check

On 2026-12-06, `npm test` passed: 70 test files, 1014 tests, 0 failed. `npm run build` passed, including `tsc --noEmit`. The focused AUT-01 suite passed 60 tests across six files. GitHub CI for the pull request must also be green before merging.

## For the individual defence

Show `src/api/httpDraftsGateway.ts` (create/list contract and error mapping), `src/components/drafts/useDrafts.ts` (load, create, refetch, double-submit guard), `src/components/drafts/CreateDraftForm.tsx` (LAB search, selection and form validation), `src/pages/DraftsRoute.tsx` (the single place where the source is chosen) and the tests listed above. Be ready to explain why the client selects an existing LAB ID but never chooses the draft ID, owner or status, how Authoring rechecks access, why server texts are not displayed, and how the demo differs from the server mode.
