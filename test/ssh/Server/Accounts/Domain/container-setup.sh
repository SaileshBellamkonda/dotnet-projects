#!/bin/sh
# A Samba AD domain controller and this system as a member of it, for the tests of domain accounts. Runs as root in the
# throwaway test container, never on a host, after the setup of the folder above. The realm is invented and the passwords
# are made here. The packages (Samba, SSSD, adcli, MIT Kerberos) are test tools alone: nothing of them is shipped.
set -eu

export DEBIAN_FRONTEND=noninteractive
realm=CORP.GOLDBULL.TEST
domain=corp.goldbull.test
secrets=/run/goldbull-domain

apt-get update -qq >/dev/null
apt-get install -y -qq --no-install-recommends samba samba-ad-dc samba-ad-provision samba-dsdb-modules samba-vfs-modules winbind \
	sssd-ad libpam-sss libnss-sss libpam-runtime adcli krb5-user >/dev/null

password() {
	echo "Aa1-$(od -An -N12 -tx1 /dev/urandom | tr -d ' \n')"
}

umask 077
mkdir -p "$secrets"
admin="$(password)"
password > "$secrets/password"
user="$(cat "$secrets/password")"

# No name service of the container's own: every name of the domain is in the hosts file.
echo "127.0.0.1 dc1.$domain dc1 member.$domain" >> /etc/hosts

rm -f /etc/samba/smb.conf
# xattr_tdb: an unprivileged container may not write the security attributes of a file.
samba-tool domain provision --realm="$realm" --domain=CORP --server-role=dc --dns-backend=NONE --host-name=dc1 --host-ip=127.0.0.1 \
	--adminpass="$admin" --option="vfs objects = dfs_samba4 acl_xattr xattr_tdb" --option="bind interfaces only = yes" \
	--option="interfaces = lo" > /tmp/goldbull-provision.log 2>&1 || { tail -30 /tmp/goldbull-provision.log >&2; exit 1; }
samba -D

cat > /etc/krb5.conf <<CONF
[libdefaults]
	default_realm = $realm
	dns_lookup_kdc = false
	dns_lookup_realm = false
	dns_canonicalize_hostname = false
	rdns = false
[realms]
	$realm = {
		kdc = dc1.$domain
		admin_server = dc1.$domain
	}
[domain_realm]
	.$domain = $realm
	$domain = $realm
CONF
chmod 644 /etc/krb5.conf

waited=0
until echo "$admin" | kinit Administrator >/dev/null 2>&1; do
	waited=$((waited + 1))
	[ "$waited" -lt 60 ] || { echo 'The domain controller does not answer.' >&2; exit 1; }
	sleep 1
done
kdestroy

for name in domain-alice domain-bob domain-closed; do
	samba-tool user create "$name" "$user" >/dev/null
done
samba-tool user disable domain-closed >/dev/null
samba-tool group add domain-operators >/dev/null
samba-tool group addmembers domain-operators domain-alice >/dev/null

# The keytab of this system, with the host principal GSS-API logins need.
echo "$admin" | adcli join --stdin-password --login-user=Administrator --domain="$domain" --domain-controller="dc1.$domain" \
	--host-fqdn="member.$domain" --computer-name=MEMBER >/dev/null

cat > /etc/sssd/sssd.conf <<CONF
[sssd]
services = nss, pam
domains = $domain

[domain/$domain]
id_provider = ad
access_provider = ad
ad_domain = $domain
ad_server = dc1.$domain
ad_hostname = member.$domain
ad_gpo_access_control = disabled
dyndns_update = false
use_fully_qualified_names = false
fallback_homedir = /home/%u
default_shell = /bin/sh
CONF
chmod 600 /etc/sssd/sssd.conf
sssd -D

waited=0
until getent passwd domain-alice >/dev/null; do
	waited=$((waited + 1))
	[ "$waited" -lt 60 ] || { echo 'SSSD does not find the accounts of the domain.' >&2; tail -20 /var/log/sssd/*.log >&2; exit 1; }
	sleep 1
done

# The home folders, which a system with a domain makes at the first login or beforehand.
umask 022
for name in domain-alice domain-bob domain-closed; do
	install -d -m 700 -o "$name" -g "$(id -gn "$name")" "/home/$name"
done

# The stacks of the system, to which the package of SSSD adds its module (pam-auth-update(8)).
cat > /etc/pam.d/goldbull-ssh <<'SERVICE'
@include common-auth
account required pam_nologin.so
@include common-account
@include common-session
SERVICE

# The ticket the GSS-API tests log in with, in the default cache of root, which runs the client.
echo "$user" | kinit domain-alice >/dev/null
