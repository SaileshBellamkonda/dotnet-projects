# Test cases: extension model

Clause text is [the extension model](../README.md#extension-model); "GoldBull design" marks a rule of this page. A problem finding stops the host at start; an information finding does not. Each case builds its own service collection.

## TC-FEAT-001 Add an item

- Clause: GoldBull design
- Preconditions: A server or client builder with the built-in features.
- Input: A package calls an `Add` verb with a new name.
- Expected: The item is registered, the feature log records it with its owner, and it can be negotiated or called.

## TC-FEAT-002 Add again by the same owner

- Clause: GoldBull design
- Preconditions: The item was added.
- Input: The same package adds the same name with the same item, or one equal to it.
- Expected: Nothing is registered twice and no finding is recorded.

## TC-FEAT-003 Add a name another package holds

- Clause: GoldBull design
- Preconditions: Package A added the name.
- Input: Package B adds it.
- Expected: A problem finding naming the seam and key; A stays in force; the host does not start.

## TC-FEAT-004 Add the name of a built-in

- Clause: GoldBull design; TRN-12 (RFC 4251 section 6)
- Preconditions: A server or client builder with the built-in features.
- Input: A package adds an algorithm under a built-in's name without removing it.
- Expected: A problem finding; the built-in is unchanged.

## TC-FEAT-005 Add an invalid name

- Clause: TRN-9 (RFC 4251 section 6); TRN-10 (RFC 4251 section 6); TRN-12 (RFC 4251 section 6)
- Preconditions: A server or client builder with the built-in features.
- Input: Names that are empty, too long, hold a comma or a space, or have two `@`.
- Expected: Refused with a problem; nothing is registered.

## TC-FEAT-006 Remove an item

- Clause: GoldBull design
- Preconditions: A server or client builder with the built-in features.
- Input: `Remove` a built-in cipher.
- Expected: It is not offered or accepted in negotiation; the log records the removal.

## TC-FEAT-007 Remove twice

- Clause: GoldBull design
- Preconditions: The item was removed.
- Input: `Remove` it again.
- Expected: An information finding; the host starts.

## TC-FEAT-008 Remove an item that was never there

- Clause: GoldBull design
- Preconditions: A server or client builder with the built-in features.
- Input: `Remove` an unknown name.
- Expected: An information finding; nothing else changes.

## TC-FEAT-009 Remove takes only its own registrations

- Clause: GoldBull design
- Preconditions: Two features share supporting services.
- Input: `Remove` one.
- Expected: Only what that item registered is gone; the other still works.

## TC-FEAT-010 Update an item

- Clause: GoldBull design
- Preconditions: A server or client builder with the built-in features.
- Input: `Update` changes an option of a built-in in place.
- Expected: The change is in force and recorded.

## TC-FEAT-011 Update twice

- Clause: GoldBull design
- Preconditions: An item updated once.
- Input: A second `Update`.
- Expected: Both apply in call order; both are recorded.

## TC-FEAT-012 Update an item that is not there

- Clause: GoldBull design
- Preconditions: A server or client builder with the built-in features.
- Input: `Update` a removed or unknown name.
- Expected: A problem finding; nothing changes; the host does not start.

## TC-FEAT-013 Use an exclusive seam

- Clause: GoldBull design
- Preconditions: A server or client builder with the built-in features.
- Input: `Use` a consumer host key verifier.
- Expected: Only that verifier is consulted.

## TC-FEAT-014 Use twice

- Clause: GoldBull design
- Preconditions: A signer already selected by the same builder.
- Input: `Use` another one.
- Expected: The later one is in force and an information finding records the replacement.

## TC-FEAT-015 Use from a second builder for a container-wide seam

- Clause: GoldBull design
- Preconditions: Two builders of one container.
- Input: Each selects a different carrier for a seam that belongs to the whole container.
- Expected: A problem finding.

## TC-FEAT-016 Verb after the container is built

- Clause: GoldBull design
- Preconditions: A built host.
- Input: A verb is called on the retained builder.
- Expected: It throws; the running features do not change.

## TC-FEAT-017 Null or missing arguments

- Clause: GoldBull design
- Preconditions: A server or client builder with the built-in features.
- Input: Verbs with a null owner, name or implementation.
- Expected: An argument exception at the call.

## TC-FEAT-018 Required feature is missing

- Clause: GoldBull design
- Preconditions: A feature that requires another, such as a policy that needs an audit sink.
- Input: Start without it.
- Expected: A problem finding; the host does not start.

## TC-FEAT-019 Start-up check reports every problem

- Clause: GoldBull design
- Preconditions: Three separate mistakes.
- Input: Start the host.
- Expected: One failure that lists all three, with seam and key and no secret or peer data.

## TC-FEAT-020 Information findings do not stop the host

- Clause: GoldBull design
- Preconditions: Only information findings.
- Input: Start.
- Expected: The host starts and logs their count.

## TC-FEAT-021 Current contract version

- Clause: GoldBull design
- Preconditions: A package built for the loaded contract.
- Input: Its verb runs.
- Expected: No finding.

## TC-FEAT-022 Other contract version

- Clause: GoldBull design
- Preconditions: A package stating another contract version, with two of its verbs called.
- Input: Start.
- Expected: One problem for the package naming both versions; the host does not start.

## TC-FEAT-023 Effective features are listed

- Clause: GoldBull design
- Preconditions: Adds, removals and a replacement.
- Input: Read the feature log.
- Expected: It lists what is in force and the history in call order with owners.

## TC-FEAT-024 Registries are per instance

- Clause: GoldBull design
- Preconditions: Two hosts in one process with different verbs.
- Input: Negotiate on both.
- Expected: Neither sees the other's features.

## TC-FEAT-025 Built-ins use only public contracts

- Clause: GoldBull design
- Preconditions: A consumer replaces each built-in kind with its own.
- Input: A full connection.
- Expected: No behaviour needs an internal contract.

## TC-FEAT-026 Consumer cipher is negotiated

- Clause: ALG-75 (ALG-G14); TRN-44 (RFC 4253 section 7.1); GoldBull design
- Preconditions: A consumer cipher `rot@example.com` added on client and server.
- Input: Connect with it first in the list.
- Expected: It is negotiated and used for packets, with its declared key, IV and block sizes.

## TC-FEAT-027 Consumer cipher on one side only

- Clause: TRN-44 (RFC 4253 section 7.1); TRN-45 (RFC 4253 section 7.1)
- Preconditions: Added on the client only.
- Input: Connect with only that cipher offered.
- Expected: Negotiation fails and both disconnect.

## TC-FEAT-028 Removed algorithm is not negotiated

- Clause: TRN-44 (RFC 4253 section 7.1); GoldBull design
- Preconditions: A built-in removed on one side.
- Input: The peer offers only it.
- Expected: No common algorithm; disconnect.

## TC-FEAT-029 Consumer audit sink is called

- Clause: OPS-6 (GoldBull design); OPS-1 (NIST SP 800-92 section 4.2)
- Preconditions: A consumer sink added beside the built-in one.
- Input: A session with authentication and a command.
- Expected: Both receive the events; removing the consumer sink stops its calls.

## TC-FEAT-030 Audit sink fails

- Clause: OPS-7 (NIST SP 800-92 section 5.1.3)
- Preconditions: A consumer sink that throws, under each failure policy.
- Input: An audited operation, once with the policy that refuses and once with the policy that continues.
- Expected: The first run refuses the operation; the second carries it out and counts one lost event.

## TC-FEAT-031 Standard algorithm name supplied by a consumer

- Clause: TRN-11 (RFC 4251 sections 6 and 8); GoldBull design
- Preconditions: A consumer supplies `ssh-ed25519` and `curve25519-sha256`, which the libraries do not ship.
- Input: Both sides add them and connect.
- Expected: They negotiate under their standard names and are called like built-ins.

## TC-FEAT-032 Consumer algorithm needs only bytes

- Clause: GoldBull design
- Preconditions: An implementation built without any .NET key type.
- Input: Use it for host key or key exchange.
- Expected: The contracts accept and return byte buffers only.

## TC-FEAT-033 Consumer algorithm declares its needs

- Clause: ALG-75 (ALG-G14); GoldBull design
- Preconditions: A consumer cipher that replaces the MAC and needs the sequence number.
- Input: Connect.
- Expected: No MAC is negotiated for it and it receives the sequence number per packet.

## TC-FEAT-034 Consumer key exchange declares its messages

- Clause: TRN-116 (draft-ietf-sshm-strict-kex-03 section 3.2); TRN-119 (draft-ietf-sshm-strict-kex-03 section 3.2); GoldBull design
- Preconditions: A consumer method with its own message numbers, strict key exchange on.
- Input: A normal and a repeated message.
- Expected: The declared messages pass; an extra one ends the connection.

## TC-FEAT-035 Consumer method not declared as acceptable

- Clause: ALG-2 (RFC 9142 sections 1.1 and 3.4); GoldBull design
- Preconditions: A consumer registers a SHA-1 based method.
- Input: Build the offer list.
- Expected: It is placed last and only after the consumer's explicit add.

## TC-FEAT-036 Consumer implementation throws

- Clause: GoldBull design
- Preconditions: A consumer cipher or signer that throws during use.
- Input: Traffic or authentication.
- Expected: The connection fails with a clear error; no plaintext is sent and no other connection is affected.

## TC-FEAT-037 Add an authentication method

- Clause: the extension contract section of the authentication requirements; GoldBull design
- Preconditions: A consumer method under `name@domain`.
- Input: A server lists it and a client runs it.
- Expected: It can give failure, partial success and success like a built-in.

## TC-FEAT-038 Add a subsystem and forwarding type

- Clause: FWD-15 (RFC 4251 section 6); FWD-16 (RFC 4254 sections 4 and 5.1); GoldBull design
- Preconditions: Consumer types under `name@domain`.
- Input: Use them end to end.
- Expected: Both work; a peer without them answers with failure.

## TC-FEAT-039 No assembly scanning

- Clause: GoldBull design
- Preconditions: A package referenced but whose verb is not called.
- Input: Start and connect.
- Expected: Nothing of the package is active.

## TC-FEAT-040 Remove the last item a host needs

- Clause: GoldBull design
- Preconditions: A server builder with the built-in features.
- Input: `Remove` every cipher, then start the host.
- Expected: A problem finding; the host does not start.

## TC-FEAT-041 A factory gets the services of the host

- Clause: GoldBull design
- Preconditions: A host with a service of its own.
- Input: A package adds an item with a factory that asks for that service.
- Expected: The factory is given it, the item is in force under the name it was added with and the feature log records it.

## TC-FEAT-042 A factory makes an item of another name

- Clause: GoldBull design
- Preconditions: A server or client builder with the built-in features.
- Input: A factory added under one name returns an item that carries another.
- Expected: The host does not start.

## TC-FEAT-043 Add a forwarding protocol with its connector and listener

- Clause: GoldBull design
- Preconditions: Consumer types under `name@domain`.
- Input: Add the protocol, its connector and its listener factory with their verbs.
- Expected: All three are registered and the feature log records each with its owner.

## TC-FEAT-044 Remove a forwarding protocol

- Clause: GoldBull design
- Preconditions: The three items of TC-FEAT-043 were added.
- Input: Remove the protocol.
- Expected: The protocol, its connector and its listener factory are gone.

## TC-FEAT-045 Add and remove forwarding policies

- Clause: GoldBull design
- Preconditions: A server or client builder with the built-in features.
- Input: Add two policies and remove one.
- Expected: Only the other one is registered; the feature log shows both additions and the removal.

## TC-FEAT-046 Add and remove channel and request handlers

- Clause: GoldBull design
- Preconditions: A named builder.
- Input: Add a channel handler, a global request handler and a channel request handler; add a second package's handler
  for the same channel type; remove the handlers.
- Expected: Each is found by the channel type and request name it serves; the second package's handler is a problem and the
  host does not start; a removed handler is gone.

## TC-FEAT-047 The random source of the host reaches a plug-in

- Clause: GoldBull design
- Preconditions: A host with a random source of its own, and one without.
- Input: A consumer key exchange is added with a factory and run.
- Expected: The factory is given the host's source, a host without one gets the default, and the context of a run gives that
  same source. The run part is checked with the key exchange cases.

## TC-FEAT-048 Select the key stores

- Clause: GoldBull design
- Preconditions: A server or client builder with the built-in features.
- Input: Select a known host store twice and an authorized key store made by a factory.
- Expected: The later known host store and the made key store are in force, the replacement is an information finding and the
  feature log records them.

## TC-FEAT-049 Add and remove extensions

- Clause: GoldBull design
- Preconditions: Consumer extensions under `name@domain`.
- Input: Add two and remove one; separately, a second package adds a name the first holds.
- Expected: Only the kept one is registered; the second package's name is a problem and the host does not start.

## TC-FEAT-050 Select a secret provider

- Clause: GoldBull design
- Preconditions: Two named builders.
- Input: Select a secret provider on one of them.
- Expected: That one has it and the other has none; the feature log records it.

## TC-FEAT-051 Extensions of a client and a server of one name

- Clause: GoldBull design
- Preconditions: A client and a server of one name in one container.
- Input: Each adds an extension under the same name, in both orders; separately, only one of them adds one.
- Expected: Each side takes its own extension only.

## TC-FEAT-052 An extension for both sides

- Clause: GoldBull design
- Preconditions: An extension added for both sides, and one more for each side.
- Input: Remove one side's own extension.
- Expected: Both sides take the shared one, and the other side keeps its own.

## TC-FEAT-053 Add the name again with another item

- Clause: GoldBull design
- Preconditions: A package added an item.
- Input: The same package adds the name again with another instance, another factory, an instance for a factory, or the
  library's own item with other settings, from one builder or from the client and the server of one name.
- Expected: A problem finding naming the seam and key, the first stays in force and the host does not start.

## TC-FEAT-054 First party verbs for both sides

- Clause: GoldBull design
- Preconditions: A client and a server of one name in one container.
- Input: Each calls the same verb of a package, some of them twice, in both orders; a profile and the verbs that add the
  algorithms it names, on one side or two; the library's own mechanism made once for each side.
- Expected: No problem finding.

## TC-FEAT-055 A feature announces for the side that turned it on

- Clause: GoldBull design
- Preconditions: A client and a server of one name in one container.
- Input: Turn session resume, host key rotation or agent forwarding on for the client, the server or both, in both
  orders.
- Expected: A side announces the feature only when the feature was turned on for it.
