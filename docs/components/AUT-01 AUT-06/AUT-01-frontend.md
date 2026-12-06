# Project component: AUT-01 frontend — draft list and draft creation form

**Team:** 11

**Student:** Nikola PR5/2023

**Specification requirements:** AUT-01 (create and edit drafts, frontend part), related: AUT-03 (input validation), AUT-04 (no evaluator key on the client), LAB-02 (metadata fields), SEC-03 (session and cookie handling), SEC-05 (safe text rendering), OPS-07 (accessible forms)

Backend side of the same component: [AUT-authoring](../AUT-authoring.md).

## Responsibilities and boundaries

- **Processes and user scenarios:**
  - A signed-in author opens the drafts page (`/drafts`), which shows a loading state, then the list of drafts or a message when there are none.
  - The author opens the creation form, searches for and selects an existing laboratory in server mode, enters a title (required, at most 120 characters), a goal (optional, at most 2000) and a laboratory type, and submits. While the request runs the button is disabled. On success the form closes and the list is loaded again from the source. On failure the message is shown and the entered values stay in the form.
  - The author opens a draft from the list and sees its title, goal and type.
  - Editing an existing draft is a separate screen and is not part of this document.
- **Contracts with other modules:**
  - `useAuth().request` (shared session request in `AuthContext`): sends the session cookie (`same-origin`) and signs the user out on `401`. All server calls of this component go through it.
  - `ProtectedRoute`: the `/drafts` route is mounted inside it. This is a convenience for the user, not a security control.
  - `DraftTypes.ts`: the only place for draft types, length limits, lab types and labels. The limits (120 and 2000) match `LabContent` in the authoring module ([AUT-authoring](../AUT-authoring.md)).
  - LAB search (backend): `searchLabs` uses `GET /api/laboratories/search` to show the caller's available laboratories. The selected ID is the existing `Laboratory.Id`; the server checks authorization again.
  - Authoring API (backend): `GET /api/authoring/drafts` returns `{ drafts: [...] }`; `POST /api/authoring/drafts` accepts `{ labId, title, goal, type }` and returns `201` with a `DraftResponse`. The server assigns the draft ID, owner and status. The HTTP gateway is `src/api/httpDraftsGateway.ts`.
- **Implementation status:**
  - Implemented and tested: drafts page, creation form with client-side validation and asynchronous submit, LAB search and selection for server creates, draft list with readable labels, draft details, loading and error states with retry, data access layer with two interchangeable sources, protected route.
  - Source of data is one build-time switch (`VITE_DRAFTS_API`): **server** (`createHttpDraftsGateway`) or **demo** (`createLocalDraftsGateway`, in memory, clearly marked on the page). The default is demo.
  - See "Remaining limitations" for what depends on the backend.

## Component architecture

```mermaid
flowchart TD
  App["App.tsx: route /drafts in ProtectedRoute"] --> Route["DraftsRoute: chooses the source"]
  Route --> Page["DraftsPage: view and selection"]
  Page --> Form["CreateDraftForm: input, client-side checks, submit state"]
  Page --> List["DraftList: table, Open action"]
  Page --> Hook["useDrafts: load, create, refetch, errors"]
  Hook --> Gw[["DraftsGateway: list, create"]]
  Gw --> Http["HttpDraftsGateway (api/drafts.ts)"]
  Gw --> Local["LocalDraftsGateway (demo, in memory)"]
  Http --> Req["useAuth().request: cookie, CSRF, 401 handling"]
  Req --> Api["Authoring API: GET and POST /api/authoring/drafts"]
  Page --> LabSearch["searchLabs: GET /api/laboratories/search"]
  LabSearch --> LAB["LAB: caller-accessible laboratories"]
  Form --> Types["DraftTypes.ts: types, limits, labels"]
  List --> Types
```

| Component | Input | Output |
| --- | --- | --- |
| `CreateDraftForm` | `submitting`, `error` | `onCreate(CreateDraftData)` returns `Promise<boolean>`; fields are cleared only on `true` |
| `DraftList` | `drafts: Draft[]` | `onOpen(draftId: string)` |
| `useDrafts(gateway)` | a `DraftsGateway` | `drafts`, `loadState`, `creating`, `createError`, `create`, `reload` |
| `DraftsGateway` | `create(data)`, `list()` | `Draft` / `Draft[]`, or `DraftsApiError` |

`DraftsPage` depends on the `DraftsGateway` interface only, so the page and its tests do not change when the source changes. `DraftsPage` keeps only the id of the selected draft and derives the draft from the list.

## Data flow diagram

```mermaid
flowchart LR
  subgraph B["Untrusted zone: browser"]
    U[Author] -->|search and select existing lab| P0((LAB picker))
    P0 -->|GET /api/laboratories/search| L[LAB search]
    L -->|available labs| P0
    U -->|title, goal, type| P1((Client-side check))
    P1 -->|rejected: message| U
    P1 -->|accepted: trimmed data| P2((Create via gateway))
    P2 -->|loaded list| D1[(Page state)]
    D1 --> P3((Render list and details))
    P3 --> U
  end
  P2 -->|POST: labId, title, goal, type, session cookie and CSRF| S
  subgraph S["Application zone: server"]
    A["Authoring API: authenticate, authorize, validate again, assign ID, status and owner"]
    DB[(Drafts)]
    A <--> DB
  end
  A -->|201 draft, or 401, 403, 422| P2
  P2 -->|GET list after create| A
```

Everything from the browser is untrusted. In server mode the selected `labId` and the three content fields are sent; the server verifies that the laboratory exists and the author may use it. Draft ID, status and owner are assigned by the server, and the response is reduced to the fields the screen shows (for example the owner ID is not kept). In demo mode no LAB or Authoring request is sent and the local gateway keeps drafts only in page memory.

## Security requirements

- **Server-side access checks:**
  - None are made by this component, because the frontend is not a security boundary. It maps server decisions to messages: `401` signs the user out through the shared request, `403` shows that the user may not work with drafts, `400` and `422` show a validation message.
  - Server messages are never displayed. Only fixed local texts are shown, so a response cannot reveal internal details.
- **Input validation and sensitive data:**
  - Title is trimmed and required, at most 120 characters. Goal is trimmed, at most 2000. Type comes from a fixed list. These checks help the user and do not replace server validation (AUT-03).
  - The form uses `noValidate`, so the application's accessible error message is always shown instead of the browser's own.
  - The request body is built field by field (`labId`, `title`, `goal`, `type`). The selected laboratory comes from LAB search; draft ID, status and owner are never sent.
  - Responses are validated before use: unknown lab types or statuses, missing ids and wrong JSON are rejected as an unexpected response.
  - Text is rendered through React, never as HTML, so a title such as `<script>` is shown as plain text (SEC-05). The data model has no secrets or evaluator keys (AUT-04).
  - Accessibility (OPS-07): labelled fields, hint and error linked with `aria-describedby`, errors in `role="alert"`, busy state on the submit button, unique accessible name for every Open button.
- **Negative scenarios (covered by tests):**
  - Empty title and title with only spaces: nothing is sent and the error is shown.
  - Server mode cannot submit until a currently displayed laboratory is selected; an ID that disappears from search results is cleared.
  - `401`, `403`, `422` on create: the message is shown, the form stays open with the entered values, the list is not reloaded.
  - An unknown error shows a general message without technical details.
  - Double click: the button is disabled and only one request is sent.
  - List failure shows an error and a retry button, and retry loads the list.
  - Malformed list or draft (unknown type or status, missing id, non-JSON): rejected without using its content.
  - Aborted request is not shown as a server error.
  - Demo mode never claims that a draft was saved and sends no network request.

## Remaining limitations

- Creating a draft requires an existing LAB `Laboratory.Id`; LAB search supplies options and Authoring rechecks access. The browser test verifies the request body contract, while backend `AuthoringHttpTests` cover the HTTP endpoint and authorization.
- Status names in `DraftTypes.ts` (`Draft`, `InReview`) follow `DraftStatus` in the authoring module. A response with another status is rejected.
- Creating a draft sends a cookie-authenticated `POST` with the shared CSRF request. CSRF retry behavior is covered in `httpDraftsGatewayCsrf.test.ts`.
- Opening a draft shows the data returned by the list. This page does not paginate; editing uses the separate `EditTaskForm` flow.
- Demo mode keeps drafts only in the memory of the open page, so they disappear on reload. The page says so.

## Evidence of work

- **Changed files / commit / pull request:** branch `feature/AUT-01-drafts-api`. Files include `frontend/src/api/httpDraftsGateway.ts`, `frontend/src/api/localDraftsGateway.ts`, `frontend/src/components/drafts/` (`useDrafts.ts`, `CreateDraftForm.tsx`, `DraftTypes.ts`), `frontend/src/pages/DraftsPage.tsx`, `frontend/src/pages/DraftsRoute.tsx`, tests and `frontend/README.md`. Pull request: https://github.com/owlCoder/security-lab/pull/277.
- **Run instructions:** [AUT-01 frontend KT2 demonstration](AUT-01-frontend-KT2-DEMO.md) and `frontend/README.md`.
- **Tests and results:** on 2026-12-06, `npm test` passed (70 files, 1014 tests) and `npm run build` passed, including `tsc --noEmit`. The focused AUT-01 suite passed 60 tests across six files; see the KT2 demonstration guide for commands.
- **Next steps:** keep the frontend request contract aligned with Authoring and LAB as those modules evolve; the server remains authoritative for laboratory access, draft ownership and content validation.
