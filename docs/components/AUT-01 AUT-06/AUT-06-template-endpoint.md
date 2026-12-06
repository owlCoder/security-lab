# AUT06 - Creating drafts from a template

`POST /api/authoring/templates/{templateId}/drafts` creates a new draft from an existing template for an existing LAB laboratory.

The request body must contain the ID of the existing laboratory:

~~~json
{
  "labId": "00000000-0000-0000-0000-000000000000"
}
~~~

The server checks that the authenticated caller may author for the laboratory. It assigns a new draft ID and sets the owner from the validated session. The new draft retains the source template ID and copies the template's title, goal and lab type. Its `labId` is the existing LAB `Laboratory.Id`. The source template remains unchanged.

## Component architecture

~~~mermaid
flowchart TD
    API["AUT-06 POST endpoint"]
    ID["AuthoringSessionSubjectResolver"]
    SESSION["Validated server session"]
    POLICY["Platform access decision"]
    SERVICE["DraftService"]
    ACCESS["IAuthoringAccess"]
    TEMPLATES["ITemplateRepository"]
    LABS["ILaboratoryDirectory"]
    LAB["Existing LAB laboratory"]
    DRAFTS["IDraftRepository"]

    API -->|"Resolves caller"| ID
    ID -->|"Reads identity from"| SESSION
    API -->|"Checks authoring.template.copy"| POLICY
    POLICY -->|"Allow"| SERVICE
    SERVICE -->|"Checks Authoring permission"| ACCESS
    SERVICE -->|"Reads source template"| TEMPLATES
    SERVICE -->|"Checks labId and caller access"| LABS
    LABS -->|"Checks existing laboratory"| LAB
    SERVICE -->|"Stores new draft"| DRAFTS
~~~

The endpoint resolves the caller through `AuthoringSessionSubjectResolver`, registered under the `AuthoringSession` key. The resolver uses the session validated by `SessionCheckMiddleware` and `SessionIdentityContext`.

The endpoint checks the `authoring.template.copy` action through the platform access decision before the use case reads the template. `DraftService` checks Authoring access again, reads the template through `ITemplateRepository`, verifies the laboratory through `ILaboratoryDirectory`, creates the new draft and stores it through `IDraftRepository`.

## Data flow diagram

~~~mermaid
flowchart TD
    CLIENT["HTTP client"]
    API["POST template copy endpoint"]
    IDENTITY["Validated session identity"]
    ACCESS["Platform access decision"]
    SERVICE["DraftService"]
    TEMPLATES[("Built-in template store")]
    LABS["LAB laboratory access check"]
    DRAFTS[("Draft repository")]
    RESPONSE["HTTP status and JSON response"]

    CLIENT -->|"POST with templateId and labId"| API
    API -->|"Resolves caller"| IDENTITY
    API -->|"Checks authoring.template.copy"| ACCESS
    ACCESS -->|"Deny: 401 or 403"| RESPONSE
    ACCESS -->|"Allow"| SERVICE
    SERVICE -->|"Checks Authoring permission"| SERVICE
    SERVICE -->|"Reads template"| TEMPLATES
    TEMPLATES -->|"Template data or no match"| SERVICE
    SERVICE -->|"Checks labId and caller access"| LABS
    LABS -->|"Allowed or not found"| SERVICE
    SERVICE -->|"Creates draft with new ID, owner, labId and sourceTemplateId"| DRAFTS
    DRAFTS -->|"Stored draft"| RESPONSE
    SERVICE -->|"Failure without storing a draft"| RESPONSE
    RESPONSE --> CLIENT
~~~

## Request and response

The request body contains only `labId`; the client cannot choose the draft ID, owner, status, source template ID or template content.

A successful `201 Created` response contains the draft fields `id`, `labId`, `sourceTemplateId`, `ownerId`, `status`, `version`, `title`, `goal`, `type` and `correlationId`.

## HTTP outcomes

| Status | Outcome |
|---|---|
| `201 Created` | The draft was created and stored. |
| `400 Bad Request` | `labId` is missing or empty, or the request is invalid. |
| `401 Unauthorized` | The request has no valid authenticated session. |
| `403 Forbidden` | The caller is not allowed to copy the template, or CSRF validation fails. |
| `404 Not Found` | `template_not_found` if the template does not exist; `laboratory_not_found` if the laboratory is missing or unavailable to the caller. |
| `409 Conflict` | A draft already exists for the laboratory. |

Errors use the response shape `{ "error": "...", "correlationId": "..." }`. Requests rejected for session, access, CSRF, template or laboratory checks do not create a draft.

## Development data and seeding

The AUT templates are built into the application; they do not need database seed data. Creating a draft from a template does require an existing LAB laboratory and a caller allowed to author for it.

Use the shared LAB development setup for a manual demo. The LAB-01 development laboratory `77777777-7777-7777-7777-777777777777` is documented as belonging to `teacher@example.com`. Do not add a separate AUT seed script to create duplicate LAB records. Integration tests use `FakeLaboratoryDirectory` and do not need shared seed data.

## HTTP verification

`backend/Platform.Authoring.Tests/Api/AuthoringHttpTests.cs` covers:

- successful template copy for an existing laboratory, including preservation of the requested `labId`;
- missing or empty `labId` and an unknown laboratory;
- an unknown template, without storing a draft;
- student access denial and denial by the central platform access decision, without storing a draft;
- draft ownership coming from the validated session, even when `Identity:DevSubjectId` differs;
- reuse of a session after its account is blocked or archived, which returns `401` without creating a draft.