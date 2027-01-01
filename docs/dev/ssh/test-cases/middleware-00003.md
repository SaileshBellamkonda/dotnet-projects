# Test cases: middleware registration, order and the pipeline runner

"GoldBull design" marks behaviour of our own. A middleware implements the server or the client middleware interface over one or more context types. "The pipeline of a context" is what a server or client runs for that context type; these cases run it directly, with a terminal step that stands for what follows. Time is controlled.

## TC-MWREG-001 Registration order is run order

- Clause: GoldBull design
- Preconditions: Middleware `a`, `b` and `c` added to a server in that order.
- Input: Run the pipeline of a request context.
- Expected: They are entered as `a`, `b`, `c`, then the terminal step, and left in the reverse order. The outcome is allowed.

## TC-MWREG-002 No matching middleware

- Clause: GoldBull design
- Preconditions: One middleware over the command context only.
- Input: Run the pipeline of the shell context.
- Expected: The middleware is not called, the terminal step runs and the outcome is allowed.

## TC-MWREG-003 Only the implemented context types

- Clause: GoldBull design
- Preconditions: One class that implements the interface for the command and the forwarding context.
- Input: Run the pipelines of the command, forwarding and shell contexts.
- Expected: It is called once for each of the first two and not for the third.

## TC-MWREG-004 A base context covers derived ones

- Clause: GoldBull design
- Preconditions: One middleware over the base server context and one over the request context.
- Input: Run the pipelines of the connection, command and custom request contexts.
- Expected: The first is called for all three, the second for the command and request contexts only.

## TC-MWREG-005 A context derived in another assembly

- Clause: GoldBull design
- Preconditions: A context type declared in the test assembly that derives from the base server context, and middleware over that type and over the base.
- Input: Run its pipeline.
- Expected: Both are called, in registration order.

## TC-MWREG-006 Refusal by not calling next

- Clause: GoldBull design
- Preconditions: Middleware `a` that returns without calling `next`, then `b`.
- Input: Run the pipeline.
- Expected: The outcome is refused; `b` and the terminal step do not run.

## TC-MWREG-007 A throw before next

- Clause: GoldBull design
- Preconditions: A middleware that throws before calling `next`.
- Input: Run the pipeline.
- Expected: The outcome is refused, the terminal step does not run and the exception does not reach the caller.

## TC-MWREG-008 Returning without awaiting next

- Clause: GoldBull design
- Preconditions: A middleware that calls `next` and returns at once, and a later middleware that waits.
- Input: Run the pipeline.
- Expected: The outcome is refused and the terminal step does not run when the later middleware finishes.

## TC-MWREG-009 Time limit

- Clause: GoldBull design
- Preconditions: A time limit and a middleware that waits forever and ignores its token.
- Input: Run the pipeline and advance the clock past the limit.
- Expected: The outcome is refused and the terminal step does not run.

## TC-MWREG-010 Time inside next does not count

- Clause: GoldBull design
- Preconditions: A middleware that passes at once and a terminal step that takes longer than the time limit.
- Input: Run the pipeline and advance the clock.
- Expected: The outcome is allowed.

## TC-MWREG-011 next is dead after a refusal or timeout

- Clause: GoldBull design
- Preconditions: A middleware that keeps `next` and is refused by the time limit.
- Input: Call the kept `next` afterwards.
- Expected: The call fails and the terminal step does not run.

## TC-MWREG-012 A second call of next

- Clause: GoldBull design
- Preconditions: A middleware that awaits `next` and calls it again.
- Input: Run the pipeline.
- Expected: The second call throws and the terminal step has run once.

## TC-MWREG-013 A throw after next

- Clause: GoldBull design
- Preconditions: A middleware that throws after `next` has returned, and a logger.
- Input: Run the pipeline.
- Expected: The outcome stays allowed and the failure is logged.

## TC-MWREG-014 The caller gives up

- Clause: GoldBull design
- Preconditions: A middleware that waits and ignores its token.
- Input: Cancel the caller's token.
- Expected: The run ends without waiting for the middleware and the terminal step does not run.

## TC-MWREG-015 The item bag

- Clause: GoldBull design
- Preconditions: Two middleware of one connection and a second connection.
- Input: The first writes items from several threads; the second reads them; the other connection reads.
- Expected: No item is lost, the later middleware sees them and the other connection sees none.

## TC-MWREG-016 Each server and client gets its own

- Clause: GoldBull design
- Preconditions: Two named servers and a client that shares the name of one, each with different middleware.
- Input: Run the pipelines of each.
- Expected: Each calls only its own, in registration order.

## TC-MWREG-017 Adding twice and removing

- Clause: GoldBull design
- Preconditions: A middleware added twice under one owner and name, and a second one added and then removed.
- Input: Run the pipeline.
- Expected: The first runs once and the removed one not at all.

## TC-MWREG-018 Instance and factory registrations

- Clause: GoldBull design
- Preconditions: One middleware added as an instance and one as a factory, on a server and on a client.
- Input: Start and run the pipelines.
- Expected: Both run.

## TC-MWREG-019 A factory that fails stops the start

- Clause: GoldBull design
- Preconditions: A registration whose factory throws, on a server and then on a client.
- Input: Start the host.
- Expected: The start fails and names the registration.

## TC-MWREG-020 Builder order

- Clause: GoldBull design
- Preconditions: Registrations `a`, `b`, `c`; a builder with a block for the base context placing `c`, then a block for the command context placing `b` then `a`.
- Input: Run the command pipeline.
- Expected: The order is `c`, `b`, `a`.

## TC-MWREG-021 Unplaced registrations run last

- Clause: GoldBull design
- Preconditions: Registrations `a`, `b`, `c` in that order and a builder that places `c` only.
- Input: Run the pipeline.
- Expected: The order is `c`, `a`, `b`.

## TC-MWREG-022 Blocks append across calls

- Clause: GoldBull design
- Preconditions: `UseMiddleware` called twice, each with one block.
- Input: Run the pipeline both blocks match.
- Expected: The entries of the first call run before those of the second.

## TC-MWREG-023 A block that does not match

- Clause: GoldBull design
- Preconditions: A command block that uses a class.
- Input: Run the shell pipeline and the command pipeline.
- Expected: The class is called for the command only.

## TC-MWREG-024 An unknown name stops the start

- Clause: GoldBull design
- Preconditions: A block that places a name nothing registers, on a server and then on a client.
- Input: Start the host.
- Expected: The start fails and gives the name.

## TC-MWREG-025 A name in the wrong block stops the start

- Clause: GoldBull design
- Preconditions: A registration over the command context, placed in the shell block.
- Input: Start the host.
- Expected: The start fails and gives the name.

## TC-MWREG-026 A context and its base on one class stop the start

- Clause: GoldBull design
- Preconditions: One class that implements the interface for the command context and for the request context.
- Input: Start the host.
- Expected: The start fails and names the class.

## TC-MWREG-027 Placed twice in overlapping blocks stops the start

- Clause: GoldBull design
- Preconditions: One middleware placed in the block for all and in the command block.
- Input: Start the host.
- Expected: The start fails and names it.

## TC-MWREG-028 Placed in blocks that do not overlap

- Clause: GoldBull design
- Preconditions: A class for the command and shell contexts, placed in both blocks.
- Input: Start the host and run both pipelines.
- Expected: The start succeeds and it runs once in each.

## TC-MWREG-029 A middleware cancels the token it passes on

- Clause: GoldBull design
- Preconditions: Middleware `a` that passes a token of its own to `next`, then `b`.
- Input: Run the pipeline; `a` cancels its token while `b` waits, and `b` then calls `next`.
- Expected: `b` sees its token cancelled, the terminal step does not run and the outcome is refused.

## TC-MWREG-030 A middleware no pipeline can run stops the start

- Clause: GoldBull design
- Preconditions: A registration that implements the interface over no context type the host knows, on a server and then on a client.
- Input: Start the host.
- Expected: The start fails and names the registration.

## TC-MWREG-031 A context type added to a host

- Clause: GoldBull design
- Preconditions: A context type of another assembly added to the host, and middleware over it.
- Input: Start the host with that middleware alone; then with one class for that context and its base.
- Expected: The first start succeeds. The second fails and names the class.
