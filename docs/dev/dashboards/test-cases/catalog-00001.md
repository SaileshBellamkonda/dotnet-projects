# Test cases: catalog and store contracts

Each case is a rule of our own, so the clause names the rule. The behaviour cases need a catalog over a store; the contract cases need the types only.

## TC-CATALOG-001 Store takes a principal

- Clause: GoldBull design: every store call is made for a user
- Preconditions: The store contract.
- Input: Inspect its operations.
- Expected: Each takes the principal as its first parameter.

## TC-CATALOG-002 Catalog takes no principal

- Clause: GoldBull design: the caller cannot name another user
- Preconditions: The catalog contract.
- Input: Inspect its operations.
- Expected: None takes a principal, user or role.

## TC-CATALOG-003 Owner is issuer and subject

- Clause: GoldBull design: users of two issuers are two users
- Preconditions: A principal without an issuer or without a subject, and one whose issuer is `OpenIdConnect`.
- Input: Create it.
- Expected: Refused.

## TC-CATALOG-004 Result carries a value only on success

- Clause: GoldBull design: a refusal carries no data
- Preconditions: None.
- Input: Create a success and each failure.
- Expected: A success has a value; a failure has none, and only a failure may be created without one.

## TC-CATALOG-005 One answer for hidden and missing

- Clause: GoldBull design: a user who may not see a dashboard is told it does not exist
- Preconditions: A dashboard of another user, not shared.
- Input: Read, update, delete and share it, and do the same with an id that does not exist.
- Expected: The same not-found answer for both.

## TC-CATALOG-006 Save conflict

- Clause: GoldBull design: a save never overwrites a newer one
- Preconditions: A dashboard changed since it was loaded.
- Input: Update it with the old version.
- Expected: A conflict; nothing is written.

## TC-CATALOG-007 Create and read

- Clause: GoldBull design: a saved definition reads back unchanged
- Preconditions: A signed-in user.
- Input: Create a dashboard and read it.
- Expected: The same definition, owned by the user, with a first version.

## TC-CATALOG-008 Copy

- Clause: GoldBull design: a copy belongs to the one who copies
- Preconditions: A dashboard shared to the user for viewing.
- Input: Copy it.
- Expected: A new dashboard owned by the user, without shares.

## TC-CATALOG-009 Delete

- Clause: GoldBull design: only the owner deletes
- Preconditions: An owner and an editor.
- Input: Each deletes it.
- Expected: The editor is refused; after the owner it is not found.

## TC-CATALOG-010 Shares

- Clause: GoldBull design: roles and everyone
- Preconditions: A share to a role and one to everyone.
- Input: Set and read the shares.
- Expected: Stored as given; a share to a single user is refused.

## TC-CATALOG-011 Favourite and default

- Clause: GoldBull design: a user has one default dashboard
- Preconditions: Two dashboards, one marked default.
- Input: Mark the other default.
- Expected: Only the other is default, for that user only.

## TC-CATALOG-012 Revisions

- Clause: GoldBull design: a bounded history is kept
- Preconditions: A dashboard saved more often than the limit.
- Input: List the revisions and read one.
- Expected: The newest ones up to the limit, each with its author.

## TC-CATALOG-013 No sign-in

- Clause: GoldBull design: nothing is done for nobody
- Preconditions: No principal.
- Input: Call every operation.
- Expected: Sign-in required; the store is not called.

## TC-CATALOG-014 Sharing with everyone

- Clause: GoldBull design: only the configured role shares with everyone
- Preconditions: An owner with and without the role.
- Input: Set a share with everyone.
- Expected: Refused without the role; a share that already exists can be kept.

## TC-CATALOG-015 Stored definition is checked on load

- Clause: GoldBull design: what was stored is untrusted
- Preconditions: A stored definition over a limit, and a broken one.
- Input: Read it.
- Expected: Invalid with reasons.

## TC-CATALOG-016 Save is checked

- Clause: GoldBull design: an invalid definition is never stored
- Preconditions: A definition over a limit, without a title, or asking for what the source does not declare.
- Input: Create and update.
- Expected: Invalid; nothing written.

## TC-CATALOG-017 Audit events

- Clause: GoldBull design: changes of who sees what are logged
- Preconditions: A logger.
- Input: Create, share and delete.
- Expected: One event each with the dashboard and the user, without titles or content.

## TC-CATALOG-018 History is for editors

- Clause: GoldBull design: earlier states may hold what was removed before sharing
- Preconditions: A viewer and an editor.
- Input: List and read revisions.
- Expected: The viewer is told not found.

## TC-CATALOG-019 Authorizer only narrows

- Clause: GoldBull design: the store has the last word
- Preconditions: An authorizer that allows everything.
- Input: A stranger reads and updates a dashboard.
- Expected: Not found.

## TC-CATALOG-020 Catalog reads in a save

- Clause: GoldBull design: a save asks a data source once
- Preconditions: Widgets that share a source and scope, and one with another scope.
- Input: Save the dashboard.
- Expected: One catalog read for each source and scope.
