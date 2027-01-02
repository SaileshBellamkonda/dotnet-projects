# An OpenLDAP server for the Docker tests of the LDAP steps (OpenLDAP Public License). Built and run, never redistributed.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends slapd ldap-utils openssl && apt-get clean && rm -r /var/lib/apt/lists/*
CMD ["sleep", "infinity"]
