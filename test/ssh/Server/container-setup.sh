#!/bin/sh
# Accounts and PAM service files of the tests that need root. Runs as root in the throwaway test container, never on a host.
set -eu
id goldbull-ssh >/dev/null 2>&1 || useradd --system --no-create-home --shell /usr/sbin/nologin goldbull-ssh
useradd --system --no-create-home --shell /usr/sbin/nologin --gid 0 goldbull-rootgroup
useradd --system --no-create-home --shell /usr/sbin/nologin --gid shadow goldbull-borrowed
useradd --system --no-create-home --shell /usr/sbin/nologin goldbull-shared
useradd --system --no-create-home --shell /usr/sbin/nologin --groups disk,goldbull-shared goldbull-member
useradd --system --no-create-home --shell /usr/sbin/nologin goldbull-front
useradd --system --no-create-home --shell /usr/sbin/nologin goldbull-other
# A second name for the user id of the service account.
useradd --system --no-create-home --shell /usr/sbin/nologin --non-unique --uid "$(id -u goldbull-ssh)" goldbull-alias
mkdir /etc/pam.d/goldbull-ssh-folder
printf '%s\n' '@include common-auth' '@include common-account' '@include common-session' > /etc/pam.d/goldbull-ssh
cp /etc/pam.d/goldbull-ssh /etc/pam.d/goldbull-ssh-open
chmod 666 /etc/pam.d/goldbull-ssh-open
