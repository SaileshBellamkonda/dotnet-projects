#!/bin/sh
# Accounts of the command line tool's tests that need root. Runs as root in the throwaway test container, never on a host.
set -eu
# The account the network processes of a separated server run as.
id goldbull-ssh >/dev/null 2>&1 || useradd --system --user-group --no-create-home --shell /usr/sbin/nologin goldbull-ssh
groupadd goldbull-forwarders
useradd --create-home --shell /bin/sh --groups goldbull-forwarders goldbull-forwarder
useradd --create-home --shell /bin/sh goldbull-shell
printf '%s\n' '@include common-auth' '@include common-account' '@include common-session' > /etc/pam.d/goldbull-ssh
