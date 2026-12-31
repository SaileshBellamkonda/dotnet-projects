# Test cases: hosting

Each case is a rule of our own, so the clause names the rule. Host tests run the sample hosts; browser cases use both render modes.

## TC-HOST-001 Both modules, one sign-in

- Clause: GoldBull design: one navigation and one sign-in
- Preconditions: A shell host with the workflow screens and dashboards.
- Input: Start it in Server and WebAssembly modes and open both.
- Expected: One sign-in and one navigation.

## TC-HOST-002 Same definition in both modes

- Clause: GoldBull design: a reload shows what was saved
- Preconditions: A saved dashboard.
- Input: Reload it in each mode.
- Expected: The same definition.

## TC-HOST-003 Without workflow

- Clause: GoldBull design: the module runs without any workflow package
- Preconditions: A host with its own data source only.
- Input: Start it and build a dashboard.
- Expected: It works.

## TC-HOST-004 No new identity setup

- Clause: GoldBull design: an existing host needs no provider change
- Preconditions: A workflow host with sign-in.
- Input: Add dashboards.
- Expected: No new scope, client or resource.

## TC-HOST-005 Missing store

- Clause: GoldBull design: a wrong wiring fails at start-up
- Preconditions: A host without a store or catalog.
- Input: Start it.
- Expected: It fails with a message that names the call.

## TC-HOST-006 No product edge

- Clause: GoldBull design: dashboards reach workflow data only through the contract
- Preconditions: The architecture rules.
- Input: Run them.
- Expected: No reference between the two products.

## TC-HOST-007 Same catalog behaviour

- Clause: GoldBull design: both render modes see one behaviour
- Preconditions: The in-process catalog and the browser catalog over the endpoints.
- Input: Run the same operations on each.
- Expected: The same values and statuses.

## TC-HOST-008 Workflow demo

- Clause: GoldBull design: the demo shows workflow screens and dashboards under one sign-in
- Preconditions: The demo on the database container it started.
- Input: Open the dashboard list.
- Expected: The starter dashboard is listed, its stored definition passes the engine's validation.
