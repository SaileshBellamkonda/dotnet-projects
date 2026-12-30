# An SSH server that offers the PowerShell subsystem, for the Docker tests of the PowerShell step. Built and run, never redistributed.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble
RUN apt-get update && apt-get install -y --no-install-recommends openssh-server && apt-get clean && rm -r /var/lib/apt/lists/*
RUN useradd --create-home --shell /bin/bash deploy && usermod -p '*' deploy && mkdir -p /run/sshd
RUN echo 'Subsystem powershell /usr/bin/pwsh -sshs -NoLogo -NoProfile' >> /etc/ssh/sshd_config
CMD ["/usr/sbin/sshd", "-D", "-e"]
