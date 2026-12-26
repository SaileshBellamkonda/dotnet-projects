#!/bin/sh
# Accounts of the account tests that need root. Runs as root in the throwaway test container, never on a host.
set -eu
groupadd --system goldbull-keys
useradd --system --no-create-home --shell /usr/sbin/nologin goldbull-reader
useradd --create-home --shell /bin/sh --groups goldbull-keys goldbull-alice
useradd --create-home --shell /bin/sh goldbull-bob
useradd --create-home --shell /bin/sh --non-unique --uid 0 --gid 0 goldbull-toor
