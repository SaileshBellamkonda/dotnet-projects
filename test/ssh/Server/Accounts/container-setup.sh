#!/bin/sh
# Accounts of the account tests that need root. Runs as root in the throwaway test container, never on a host.
set -eu
# The account the network processes of a separated server run as.
id goldbull-ssh >/dev/null 2>&1 || useradd --system --user-group --no-create-home --shell /usr/sbin/nologin goldbull-ssh
groupadd --system goldbull-keys
useradd --system --no-create-home --shell /usr/sbin/nologin goldbull-reader
useradd --create-home --shell /bin/sh --groups goldbull-keys goldbull-alice
useradd --create-home --shell /bin/sh goldbull-bob
useradd --create-home --shell /bin/sh --non-unique --uid 0 --gid 0 goldbull-toor

# The accounts of the login tests. The password is a test value, repeated in the tests.
for user in goldbull-pam goldbull-expired goldbull-stale goldbull-locked goldbull-empty goldbull-closed goldbull-late goldbull-killed goldbull-stopped; do
	useradd --create-home --shell /bin/sh "$user"
	echo "$user:Correct-horse-1" | chpasswd
done
echo 'goldbull-toor:Correct-horse-1' | chpasswd
usermod --shell /usr/sbin/nologin goldbull-closed
chage --lastday 0 goldbull-expired
chage --expiredate 1 goldbull-stale
passwd --lock goldbull-locked >/dev/null
passwd --delete goldbull-empty >/dev/null

# A way for a user to run a program as user 0, as sudo does.
cp /usr/bin/setpriv /usr/local/bin/goldbull-as-root
chmod 4755 /usr/local/bin/goldbull-as-root

# X forwarding writes the authority files with xauth(1).
apt-get update -qq >/dev/null
apt-get install -y -qq xauth >/dev/null

# The service of the server: the system's own stacks, the file that stops logins and a record of each session.
cat > /usr/local/bin/goldbull-pam-record <<'RECORD'
#!/bin/sh
# The tests make a module slow by these files.
[ "$PAM_TYPE" = open_session ] && [ -f /tmp/goldbull-slow-open ] && sleep 4
[ "$PAM_TYPE" = close_session ] && [ -f /tmp/goldbull-slow-close ] && sleep 8
echo "$PAM_TYPE $PAM_USER" >> /var/log/goldbull-pam.log
RECORD
chmod 755 /usr/local/bin/goldbull-pam-record
cat > /etc/pam.d/goldbull-ssh <<'SERVICE'
@include common-auth
account required pam_nologin.so
@include common-account
session required pam_exec.so /usr/local/bin/goldbull-pam-record
@include common-session
SERVICE
# A service whose account rule lets in local logins alone (access.conf(5)).
printf '%s\n' '- : ALL : ALL EXCEPT LOCAL' > /etc/security/goldbull-local.conf
printf '%s\n' '@include common-auth' 'account required pam_access.so accessfile=/etc/security/goldbull-local.conf' '@include common-account' '@include common-session' > /etc/pam.d/goldbull-ssh-local
