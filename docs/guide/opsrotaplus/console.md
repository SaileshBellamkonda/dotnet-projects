# OpsRotaPlus screens

The screens show who is on call, the alerts and the rota, and let you change them in a browser. The
[on-call service](service.md#screens) serves them, and `GoldBull.OpsRotaPlus.Ui` adds them to a
[UI shell](../ui/shell.md) of your own. They work at the width of a phone and show times in your browser's time zone.
They are web pages: there is no phone app.

The screens call the [REST API](alert-sources.md#calling-the-api) with your token and nothing else, so everything they
do is also possible over the API.

## Screens and what you may do

The screens offer only the actions your [scopes](service.md#access) allow, and the API refuses the rest whatever a
screen shows. A scope that you are given or lose takes effect at your next sign-in.

| Screen | Shows | To change it |
|---|---|---|
| On call | who is on call in each assignment group, and until when | nothing to change |
| Alerts | the open alerts with severity and deadline, refreshed every 15 seconds; one alert with its labels and history | `respond` to acknowledge, resolve, reassign and refresh the deadline; `manage` to link a ticket |
| Schedule | who works when, with hand-overs | `respond` to hand over your own shift; `manage` for any |
| Escalation levels | who is told, or who takes over, when nobody acknowledges | `manage` |
| SLA targets | how long an alert of a severity may take to be resolved | `manage` |
| Automation rules | which workflow an alert starts | `admin`, which is also needed to see the screen |
| People | users, groups of people and assignment groups | `manage` for groups; `admin` for users |
| Calendar feeds | the addresses that calendar programs read | `read` for a feed of your own shifts; `manage` for others |

A link in a ticket reference is shown as a link only when it is an `http` or `https` address. Labels and annotations
come from the sender of an alert and are shown as text.

A time you type, such as the start of a hand-over, is read in your browser's time zone. A time that the clock skips is
refused. For a time that occurs twice, a start takes the earlier one and an end the later one, and the screen shows the
offset it took.

## Handing over a shift

A hand-over, or override, puts one person on call in place of another for a period. The rota itself is not changed.

- With `respond` you hand over your own shifts, up to the end of a shift of yours in that group. With `manage` you hand over anyone's, or the whole group: then the new
  person alone is on call, whatever else the rota and other hand-overs say for that time.
- **The new person is not asked to accept.** They are told by e-mail, SMS or push, and the override records who added
  it. Cancelling one tells the other party, unless that party cancelled it.
- The new person needs no shift of their own.
- The replaced person or a manager cancels an override. One that is over cannot be cancelled.
- While a notice is not confirmed, the schedule shows the override as **not notified**. The override is in force all the
  same. The notice is retried for about an hour, so tell the person yourself if the mark stays.

A hand-over is refused when:

- the end is not after the start, or is already past;
- without `manage`, no shift of yours in the group lasts to the end of the override;
- the new person is the replaced one, is switched off, or has no address for e-mail, SMS or push;
- it overlaps another override of the same group for the same person, or another one of the whole group;
- one person would be replaced and replacing at the same time in a group, so there are no chains.

An override changes who is on call from its start. An open alert keeps the person it is assigned to as long as that
person is still on call. With two people on shift, handing over one of them leaves the alerts assigned to the other
where they are. See [who is paged](escalation.md#levels-delays-and-conditions).

## Calendar feeds

A feed is an address that a calendar program subscribes to, so that your on-call times show in your calendar.

- **A calendar is not live.** The program fetches the address on its own schedule, often hours apart. A hand-over made
  today may show tomorrow. Look at the Schedule screen, not at your calendar, before you rely on who is on call.
- **The address is a password.** Anyone who has it can read that schedule without signing in. It is shown once, when you
  create the feed, and cannot be read again. Do not paste it into tickets or chats.
- A feed of your own shifts needs `read`. A feed of a group or of another person needs `manage`. Only an active user of
  the rota creates one.
- A feed holds the last 30 days and the next 90. A feed of a group names people by their full name, or `Somebody`.
- **To revoke a feed**, press Revoke on the Calendar feeds screen: its creator or a manager may. It stops answering at
  the next request. To replace an address, create a new feed and revoke the old one.
- A feed also stops answering when its creator, or the person it is about, is switched off. It does **not** stop when
  its creator only loses a scope, or when an assignment group is switched off: revoke it then.
- A feed has no expiry date. A person does not see, and cannot revoke, a feed of their own shifts that somebody else
  created; ask a manager.
- A revoked, unknown or stopped feed gets the same `404`.

## People

Switching a person off warns when an escalation level names them, or they have a coming shift or take part in a coming
override. The lists show active entries only. To switch a person back on, use the API with their id:
`PATCH /opsrotaplus/v1/users/{id}` with `{ "isActive": true }`, which needs `admin`.

## What the screens do not do

- There is no phone app, and nobody can acknowledge by answering a message or a call.
- There is no guarantee that a page arrives. Providers, networks and devices can lose it.
- A subscribed calendar is not live.
- There are no recurring rotations: every shift is entered for its own period. There are no requests to swap shifts.

## What to monitor

Besides [what to watch for the service](service.md#what-to-monitor):

- **Overrides marked not notified.** The person may not know that they are on call.
- **Calendar feeds nobody knows or uses.** The list on the Calendar feeds screen, which a manager sees in full, shows who
  created each feed and when. The service records no use of a feed, so ask the creator, and revoke what nobody claims.
