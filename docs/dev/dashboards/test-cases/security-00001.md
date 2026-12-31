# Test cases: security

Each case is a rule of our own, so the clause names the rule. Endpoint cases run against the shell's test host with its test identity provider.

## TC-SECURITY-001 Anonymous call

- Clause: GoldBull design: an endpoint answers, it does not redirect
- Preconditions: No sign-in.
- Input: Call every dashboard endpoint.
- Expected: 401 with no redirect and no page.

## TC-SECURITY-002 Request forgery

- Clause: GoldBull design: the anti-forgery header and origin are required
- Preconditions: A signed-in user.
- Input: Call without `X-UI-CSRF`, and with a cross-site `Sec-Fetch-Site`.
- Expected: 403, nothing changed.

## TC-SECURITY-003 Statuses survive the shell

- Clause: GoldBull design: error pages do not replace answers
- Preconditions: A signed-in user.
- Input: Provoke 404 and 409 on GET, PUT and DELETE.
- Expected: The status and body of the endpoint, marked `no-store`.

## TC-SECURITY-004 Body after checks

- Clause: GoldBull design: a refused caller's body is not read
- Preconditions: No sign-in and a broken body.
- Input: Post it.
- Expected: 401, not 400.

## TC-SECURITY-005 Owner key

- Clause: GoldBull design: the owner is the subject claim and its issuer
- Preconditions: A sign-in that adds user-info claims.
- Input: Create a dashboard.
- Expected: The issuer is the token issuer; a subject claim issued by the sign-in scheme is refused.

## TC-SECURITY-006 Another user's dashboard

- Clause: GoldBull design: guessing an id gives nothing
- Preconditions: A dashboard of another user.
- Input: Call every operation with its id.
- Expected: Not found, as for an unknown id.

## TC-SECURITY-007 Viewer's own rights

- Clause: GoldBull design: sharing grants the definition only
- Preconditions: A rich dashboard shared to a viewer with few workflow rights.
- Input: Open it.
- Expected: Each widget shows only what the viewer may read.

## TC-SECURITY-008 Restricted viewer

- Clause: GoldBull design: name patterns hold for dashboards
- Preconditions: A viewer restricted to some workflow names, and a denied hub.
- Input: Open a shared dashboard.
- Expected: Only allowed names; the hub is refused.

## TC-SECURITY-009 Hostile definition

- Clause: GoldBull design: a stored definition is untrusted input
- Preconditions: A definition with unknown datasets, huge lists, deep JSON and markup.
- Input: Load it.
- Expected: Rejected or shown as text; no query beyond the limits.

## TC-SECURITY-010 Editor identity

- Clause: GoldBull design: who saved a dashboard is shown to those who can edit it
- Preconditions: A dashboard shared to a role and to everyone for viewing.
- Input: List it, open it and ask for its history as a viewer, then as the owner and an editor.
- Expected: The viewer gets no editor name and no history; the owner and the editor get the name.
