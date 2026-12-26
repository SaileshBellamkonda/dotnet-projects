# Test cases: public key subsystem

Clause ids are requirements of [the key requirements](../spec/keys.md) (KEY), and OPS ids are those of [the operations requirements](../spec/operations.md). Unless a case says otherwise, the client
has authenticated as `alice`, the server offers the `publickey` subsystem with an in-memory store and both sides have
exchanged `version`. Status names and numbers are those of the status code paragraph of the key requirements.

## TC-PKSUB-001 Version exchange

- Clause: KEY-29 (RFC 4819 section 3.4)
- Preconditions: A raw client.
- Input: Open the subsystem and send `version` 2.
- Expected: The server sends `version` once and both use 2.

## TC-PKSUB-002 Lower version wins

- Clause: KEY-29 (RFC 4819 section 3.4)
- Preconditions: A raw client.
- Input: `version` 9.
- Expected: The server sends its own version once and both use it, the lower one.

## TC-PKSUB-003 Version below 2

- Clause: KEY-G16 (RFC 4819 section 3.4)
- Preconditions: A raw client.
- Input: `version` 1.
- Expected: A status SSH_PUBLICKEY_VERSION_NOT_SUPPORTED, then the subsystem closes; the connection stays.

## TC-PKSUB-004 Client waits for the answer

- Clause: KEY-30 (RFC 4819 section 3.2)
- Preconditions: A raw server that delays its status.
- Input: The client is asked to add two keys at once.
- Expected: The second request is sent only after the status of the first.

## TC-PKSUB-005 Add and list

- Clause: KEY-31 (RFC 4819 sections 3.3 and 4.3)
- Preconditions: An empty store.
- Input: `add` of an nistp256 key with a `comment`, then `list`.
- Expected: The add ends with status 0; the list returns one `publickey` answer with the key and comment, followed
  by status 0.

## TC-PKSUB-006 Remove

- Clause: KEY-31 (RFC 4819 sections 3.3 and 4.3); the status code paragraph (RFC 4819 section 3.3.1)
- Preconditions: One stored key.
- Input: `remove` with its blob, then the same again.
- Expected: Status 0, then status KEY_NOT_FOUND.

## TC-PKSUB-007 List attributes

- Clause: KEY-31 (RFC 4819 sections 3.3 and 4.3); the request list paragraph
- Preconditions: A server that supports `comment` and `from`.
- Input: `listattributes`.
- Expected: One answer per supported attribute, then status 0.

## TC-PKSUB-008 Unknown request

- Clause: KEY-32 (RFC 4819 section 3.3)
- Preconditions: A raw client.
- Input: A request named `frobnicate`, then `list`.
- Expected: Status REQUEST_NOT_SUPPORTED, then a normal list; the subsystem stays open.

## TC-PKSUB-009 Only the user's own keys

- Clause: KEY-33 (RFC 4819 sections 3 and 5); the status code paragraph (RFC 4819 section 3.3.1)
- Preconditions: Keys stored for `alice` and `bob`.
- Input: `alice` lists, then removes the blob of a key of `bob`.
- Expected: Only the keys of `alice` are listed; the removal gets KEY_NOT_FOUND and the key of `bob` stays.

## TC-PKSUB-010 Restricted key

- Clause: KEY-34 (RFC 4819 section 3.1)
- Preconditions: `alice` authenticated with a key that carries a `command-override` restriction.
- Input: Request the subsystem; then with a key that has a restriction and a `subsystem` list naming it.
- Expected: CHANNEL_FAILURE each time; nothing is read from or written to the store. A key whose only restriction is a
  `subsystem` list naming the subsystem may start it.

## TC-PKSUB-011 Policy forbids the subsystem

- Clause: KEY-34 (RFC 4819 section 3.1); OPS-34 of the operations requirements
- Preconditions: A policy that denies the subsystem to `alice`.
- Input: Request it.
- Expected: CHANNEL_FAILURE.

## TC-PKSUB-012 Unimplemented critical attribute

- Clause: KEY-35 (RFC 4819 section 4.1)
- Preconditions: A server that does not implement `x11`.
- Input: `add` with `x11` marked critical, then the same marked not critical.
- Expected: The first gets ATTRIBUTE_NOT_SUPPORTED and stores nothing; the second stores the key.

## TC-PKSUB-013 Existing key without overwrite

- Clause: KEY-36 (RFC 4819 section 4.1)
- Preconditions: A stored key with a comment.
- Input: `add` of the same key with another comment and overwrite false, then with overwrite true.
- Expected: KEY_ALREADY_PRESENT and the old comment stays; then status 0 and the new comment.

## TC-PKSUB-014 From list

- Clause: KEY-37 (RFC 4819 section 4.1)
- Preconditions: A key added with `from` naming `192.0.2.10`.
- Input: Authenticate with that key from `192.0.2.10` and from `192.0.2.11`.
- Expected: The first succeeds; the second is refused.

## TC-PKSUB-015 Restrictions cannot be overwritten away

- Clause: KEY-38 (RFC 4819 section 5); GoldBull design: ACCESS_DENIED
- Preconditions: An administrator stored the key of `alice` with `command-override`.
- Input: `alice` adds the same key with overwrite true and no attribute.
- Expected: Status ACCESS_DENIED, and the restriction stays.

## TC-PKSUB-016 Offer to disable password authentication

- Clause: KEY-39 (RFC 4819 section 1)
- Preconditions: A server with the setting that disables password authentication after the first key.
- Input: `alice` adds a first key and reconnects with a `password` attempt.
- Expected: USERAUTH_FAILURE and `password` is not in the method list; with the setting off the password still
  works.

## TC-PKSUB-017 Restrictions of attributes

- Clause: the attributes paragraph (RFC 4819 section 4.1); KEY-64 (RFC 4819 section 4.1)
- Preconditions: Keys added with an empty `command-override`, an empty `subsystem`, an empty `port-forward` and an
  empty `reverse-forward`.
- Input: Log in with each and try `exec`, `shell`, a subsystem, `direct-tcpip` and `tcpip-forward`.
- Expected: With the empty `command-override` `exec` and `shell` fail, and so does a subsystem, since the key has no
  `subsystem` list of its own (our reading, stricter than the text); each other empty list refuses everything of its
  kind.

## TC-PKSUB-018 Version 3 name

- Clause: the version paragraph of the subsystem (RFC 4819, RFC 7076); KEY-29 (RFC 4819 section 3.4); GoldBull
  design: the server always includes the namespace (RFC 7076 section 5.3 makes it optional)
- Preconditions: The server offers `publickey@p6r.com`.
- Input: Open it with `version` 3, then add a key and list it.
- Expected: Version 3 is used and the list carries the namespace and attributes.

## TC-PKSUB-019 Certificate add and list

- Clause: KEY-41 (RFC 7076 sections 4.1 and 4.2); the request list paragraph (RFC 7076 section 4.3)
- Preconditions: Version 3; `alice` may manage certificates in namespace `ssh`.
- Input: `add-certificate` with one namespace, `list-certificates`, `remove-certificate`.
- Expected: Status 0 for each, and the list holds the certificate between the add and the removal.

## TC-PKSUB-020 Certificate without permission

- Clause: KEY-40 (RFC 7076 sections 4.1, 4.2 and 6)
- Preconditions: `alice` may not manage certificates.
- Input: `add-certificate` and `remove-certificate`.
- Expected: Each gets status 195 and the store is unchanged.

## TC-PKSUB-021 Namespace that may not be created

- Clause: KEY-67 (RFC 7076 sections 4.1 and 5.1)
- Preconditions: `alice` may not create namespaces.
- Input: `add-certificate` naming a namespace that does not exist.
- Expected: Status 196 and nothing is stored.

## TC-PKSUB-022 Missing or repeated namespace

- Clause: KEY-41 (RFC 7076 sections 4.1 and 4.2); GoldBull design: GENERAL_FAILURE
- Preconditions: Version 3.
- Input: `add-certificate` with no `namespace`, and one with two.
- Expected: Each gets status GENERAL_FAILURE and nothing is stored.

## TC-PKSUB-023 Certificate status codes

- Clause: the status code paragraph (RFC 7076 section 3.1)
- Preconditions: One stored certificate.
- Input: Remove an unknown certificate, add the stored one again without overwrite, and add a format the server
  cannot read.
- Expected: Status 192, 194 and 193 in that order.

## TC-PKSUB-024 Namespace name limit

- Clause: the namespace paragraph (RFC 7076 section 3.3); GoldBull design: GENERAL_FAILURE
- Preconditions: Version 3.
- Input: Namespace names of 300 and of 301 characters.
- Expected: The first is accepted; the second gets GENERAL_FAILURE.

## TC-PKSUB-025 Critical attribute on remove and list

- Clause: KEY-G7 (RFC 7076 section 5.2); GoldBull design: ATTRIBUTE_NOT_SUPPORTED
- Preconditions: Version 3 and one stored key.
- Input: `remove` and `list`, each with an unknown attribute marked critical.
- Expected: Each gets ATTRIBUTE_NOT_SUPPORTED and the key stays.

## TC-PKSUB-026 Storage limit

- Clause: the status code paragraph (RFC 4819 section 3.3.1); GoldBull design: the limit is a setting
- Preconditions: The limit of stored keys per user set to 2, with 2 keys stored.
- Input: `add` of a third key.
- Expected: STORAGE_EXCEEDED.

## TC-PKSUB-027 Packet length limit

- Clause: KEY-G6 (RFC 4819 section 3.2)
- Preconditions: The default limit of 256 KiB.
- Input: A packet of length 262144, then on a new channel one of length 262145.
- Expected: The first is processed; the second closes the channel before its body is buffered, and the connection
  stays.

## TC-PKSUB-028 Truncated request

- Clause: KEY-G6 (RFC 4819 section 3.2); GoldBull design: GENERAL_FAILURE
- Preconditions: A raw client.
- Input: An `add` whose attribute count is larger than the attributes that follow.
- Expected: Status GENERAL_FAILURE and nothing is stored.

## TC-PKSUB-029 Expiry time of an administrator

- Clause: KEY-38 (RFC 4819 section 5); KEY-G26
- Preconditions: Two keys of `alice` with an expiry time, one stored by an administrator and one by `alice`.
- Input: Overwrite and remove the administrator's key; overwrite the other.
- Expected: ACCESS_DENIED twice; the overwrite succeeds and keeps the expiry time.

## TC-PKSUB-030 Compulsory attributes

- Clause: the request list paragraph (RFC 4819 section 4.4); KEY-G27
- Preconditions: A server with compulsory `x11` and `port-forward`, then one with compulsory `from`.
- Input: `add` with a `port-forward` list; `add` without and with `from`.
- Expected: The stored key carries empty `x11` and `port-forward`; without `from` ACCESS_DENIED, with it success.

## TC-PKSUB-031 Policy that refuses or fails

- Clause: KEY-40 (RFC 7076 sections 4.1, 4.2 and 6); KEY-33 (RFC 4819 sections 3 and 5)
- Preconditions: An access policy that answers no, and one that throws.
- Input: `remove` of a key and `add-certificate`.
- Expected: ACCESS_DENIED and ACTION_NOT_AUTHORIZED; nothing changes.

## TC-PKSUB-032 Certificate and attribute limits

- Clause: the status code paragraph (RFC 4819 section 3.3.1); KEY-G29
- Preconditions: At most 1 certificate per user and 2 attributes per request.
- Input: A second certificate; an `add` with 3 attributes.
- Expected: STORAGE_EXCEEDED and GENERAL_FAILURE.

## TC-PKSUB-033 Answer length limit of the client

- Clause: KEY-G29
- Preconditions: A client that accepts 200 bytes for one answer and a server with two keys.
- Input: `list`, then `listattributes`.
- Expected: Both calls fail; without a status the client is not used again.

## TC-PKSUB-034 Visible namespaces

- Clause: the namespace paragraph (RFC 7076 sections 4.4 and 6)
- Preconditions: Certificates of `alice` in one namespace and of `bob` in another.
- Input: `list-namespaces`, with and without permission to manage certificates.
- Expected: `ssh` and the user's own; the other one only with the permission.

## TC-PKSUB-035 Key of another namespace

- Clause: KEY-67 (RFC 7076 sections 4.1 and 5.1); KEY-G28
- Preconditions: Version 3, a namespace `kmip` that exists.
- Input: `add` naming `kmip` and a new namespace; `remove` and `list` naming `kmip`.
- Expected: ACTION_NOT_AUTHORIZED, CANNOT_CREATE_NAMESPACE, KEY_NOT_FOUND and an empty list; nothing is stored.

## TC-PKSUB-036 Key-only policy

- Clause: KEY-39 (RFC 4819 section 1)
- Preconditions: `alice` has a key; wrapped policies that demand a second factor, or admit nobody.
- Input: Ask for the requirement of `alice` and of a user without a key.
- Expected: The public key takes the place of the password and the second factor stays; an account that admits nobody
  stays closed; a user without a key gets the wrapped requirement.

## TC-PKSUB-037 Changes are audited

- Clause: OPS-1, OPS-2, OPS-3
- Preconditions: An audit recorder on the server.
- Input: `add`, `list` and `remove` of one key.
- Expected: Two `authorized-key` events with outcome success, the user, the connection and the SHA-256 fingerprint;
  `list` gives none.

## TC-PKSUB-038 Refused and failed changes are audited

- Clause: OPS-1
- Preconditions: At most 2 keys per user; `alice` has one preset by an administrator and one of their own.
- Input: `remove` of the preset key and of an unknown one; `add` of a third key and of one already there.
- Expected: Events with outcome denied or failure that name the status.

## TC-PKSUB-039 Malformed change is audited

- Clause: OPS-1
- Preconditions: A raw client.
- Input: An `add` that ends after the algorithm name.
- Expected: GENERAL_FAILURE and a failure event without a fingerprint.

## TC-PKSUB-040 Store failure after the record

- Clause: OPS-1
- Preconditions: A store that cannot write.
- Input: `add`.
- Expected: GENERAL_FAILURE; a success event for the attempt, then a failure event.

## TC-PKSUB-041 Change that cannot be recorded

- Clause: OPS-7
- Preconditions: A recorder that does not take `authorized-key` events; `alice` has a key.
- Input: `add` of another key and `remove` of the stored one.
- Expected: GENERAL_FAILURE for both; the store is unchanged.

## TC-PKSUB-042 Certificate changes are audited

- Clause: OPS-1, OPS-2
- Preconditions: Version 3, a certificate store and an access policy.
- Input: `add-certificate`, `remove-certificate` twice, and `add-certificate` in a namespace that may not be created.
- Expected: Events with the namespace as target and the fingerprint of the certificate: success, success, failure,
  denied.
