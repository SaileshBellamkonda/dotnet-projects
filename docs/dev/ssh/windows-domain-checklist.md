# Windows domain checklist for operating system accounts

A test run by hand of [operating system accounts](../../guide/ssh/accounts.md#windows) on a Windows domain, here
`gold-bull.in`. CI runs the Windows code on a Windows Server 2022 machine with local accounts only: **nothing below has
been tried on a domain**. An expected result is what the code is written to do, not an observed one.

Write no password, machine name or address into this page or into what you send back. In the commands:

| Placeholder | Stands for |
|---|---|
| `SERVER` | the full name of the test server, ending in `.gold-bull.in` |
| `NB` | the NetBIOS name of the domain (`echo %USERDOMAIN%` on a member) |

## Before you start

- A member server of the domain that may be thrown away, not a domain controller, with the .NET 10 SDK and a clone of
  this repository. A second member as the client, with the Windows OpenSSH client.
- Domain accounts made for this run: `check1` and `check2`, ordinary users, and `checkadm`, a member of the server's
  local `Administrators`. Delete them afterwards.
- A lockout threshold of 5 or more, or none, in the domain policy.
- Every account of the domain can log in to this test server while it runs. Keep port 2222 closed to other networks.

## The test server

Make a folder outside the clone with these two files. Replace `CLONE` with the path of the clone.

`SshCheck.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <NoWarn>$(NoWarn);GBSSH001</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="CLONE\src\ssh\Server\Ssh.Server.csproj" />
    <ProjectReference Include="CLONE\src\ssh\Server\Accounts\Ssh.Server.Accounts.csproj" />
    <ProjectReference Include="CLONE\src\ssh\Server\Terminal\Ssh.Server.Terminal.csproj" />
    <ProjectReference Include="CLONE\src\ssh\Server\Policy\Ssh.Server.Policy.csproj" />
    <ProjectReference Include="CLONE\src\ssh\Sftp\Server\Ssh.Sftp.Server.csproj" />
    <ProjectReference Include="CLONE\src\ssh\Tunnels\Tcp\Ssh.Tunnels.Tcp.csproj" />
    <ProjectReference Include="CLONE\src\ssh\Agent\Ssh.Agent.csproj" />
    <ProjectReference Include="CLONE\src\ssh\Tunnels\X11\Ssh.Tunnels.X11.csproj" />
    <ProjectReference Include="CLONE\src\ssh\Authentication\Gssapi\Ssh.Authentication.Gssapi.csproj" />
    <ProjectReference Include="CLONE\src\ssh\Audit\Ssh.Audit.csproj" />
    <PackageReference Include="Microsoft.Extensions.Hosting" Version="10.0.0" />
  </ItemGroup>
</Project>
```

`Program.cs` (it allows everything a session can ask for, and forwarding on the loopback only):

```csharp
using System.Security.Cryptography;

using GoldBull.Ssh.Agent;
using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Authentication.Gssapi;
using GoldBull.Ssh.Features;
using GoldBull.Ssh.Forwarding;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Terminal;
using GoldBull.Ssh.Sftp.Server;
using GoldBull.Ssh.Tunnels.Tcp;
using GoldBull.Ssh.Tunnels.X11;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

static void AddFeatures(ISshServerBuilder server)
{
    server.UseOperatingSystemAccounts("check");
    server.UseTerminalHandler("check");
    server.ConfigureChannels(channels => channels.AddSftpServer("check", options => options.Enabled = true));
    server.ConfigureForwarding(forwarding =>
    {
        forwarding.AddTcpForwarding("check");
        forwarding.AddAgentForwarding("check");
        forwarding.AddX11Forwarding("check");
    });
}

if (await SshServerProcess.TryRunChildAsync(args, () =>
{
    ServiceCollection child = new();
    AddFeatures(child.AddSshServer());

    return child.BuildServiceProvider();
}))
{
    return Environment.ExitCode;
}

if (args is ["--make-host-key", var path])
{
    using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    File.WriteAllText(path, key.ExportPkcs8PrivateKeyPem());

    return 0;
}

// Arguments: host key file, NetBIOS name of the domain, then the administrators that may log in.
string hostKey = args[0];
string netbios = args[1];
string[] privileged = args[2..];

HostApplicationBuilder host = Host.CreateApplicationBuilder();
ISshServerBuilder server = host.Services.AddSshServer();
AddFeatures(server);
server.AddHostKeyFile("check", "host", hostKey)
    .UpdateListenOptions("check", options => options.Port = 2222)
    .UpdateServerOptions("check", options => options.AllowAdministratorLogin = privileged.Length > 0)
    .AddAuthenticationMethod("check", new SshGssapiWithMicServerMethod([new SshKerberosMechanism()], new DomainMapper(netbios)))
    .AddAccessPolicy("check", "rules", options =>
    {
        foreach (SshSessionAccessKind kind in new[] { SshSessionAccessKind.Login, SshSessionAccessKind.Shell, SshSessionAccessKind.Command, SshSessionAccessKind.Subsystem })
        {
            options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = kind });
        }

        foreach (string network in new[] { "127.0.0.0/8", "::1/128" })
        {
            options.Forwarding.Add(new SshForwardingAccessRule { Effect = SshAccessRuleEffect.Allow, Operation = SshForwardingOperation.Connect, Network = network });
            options.Forwarding.Add(new SshForwardingAccessRule { Effect = SshAccessRuleEffect.Allow, Operation = SshForwardingOperation.Listen, Network = network });
        }

        options.Forwarding.Add(new SshForwardingAccessRule { Effect = SshAccessRuleEffect.Allow, Operation = SshForwardingOperation.Listen, ProtocolName = "agent" });
        options.Paths.Add(new SshPathAccessRule { Effect = SshAccessRuleEffect.Allow, Folder = "/" });
    });
server.ConfigureGovernance(governance =>
{
    governance.AddAuditTrail("check");
    governance.AddAuditSink("check", "console", new ConsoleAudit());
});

foreach (string name in privileged)
{
    server.UseOperatingSystemAccounts("check", options => options.PrivilegedAccounts.Add(name));
}

await host.Build().RunAsync();

return 0;

internal sealed class ConsoleAudit : ISshAuditSink
{
    public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
    {
        string details = auditEvent.Properties is { } all ? string.Join(' ', all.Select(pair => $"{pair.Key}={pair.Value}")) : "";
        Console.WriteLine($"AUDIT {auditEvent.Time:O} {auditEvent.Type} {auditEvent.Outcome} user={auditEvent.UserName} {details}");

        return ValueTask.CompletedTask;
    }
}

// The principal is printed, since the form Windows gives it has not been observed.
internal sealed class DomainMapper(string netbios) : ISshGssPrincipalMapper
{
    public ValueTask<string?> MapAsync(string principal, string requestedUserName, CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"GSSAPI principal={principal} requested={requestedUserName}");
        string user = requestedUserName[(requestedUserName.IndexOf('\\') + 1)..].Split('@')[0];
        bool same = principal.Equals($"{netbios}\\{user}", StringComparison.OrdinalIgnoreCase)
            || principal.Equals($"{user}@gold-bull.in", StringComparison.OrdinalIgnoreCase);

        return ValueTask.FromResult(same ? requestedUserName : null);
    }
}
```

Publish it, install it and give it a host key, in an elevated PowerShell. `*S-1-5-18` is SYSTEM and `*S-1-5-32-544` the
administrators, whatever the language of the system.

```powershell
dotnet publish -c ReleaseLocal -r win-x64 --self-contained -o "$env:ProgramFiles\SshCheck"
icacls "$env:ProgramFiles\SshCheck" /setowner "*S-1-5-32-544" /t
$data = "$env:ProgramData\SshCheck"
New-Item -ItemType Directory $data
& "$env:ProgramFiles\SshCheck\SshCheck.exe" --make-host-key "$data\host_key"
icacls $data /setowner "*S-1-5-32-544" /t
icacls "$data\host_key" /inheritance:r /grant:r "*S-1-5-18:F" "*S-1-5-32-544:F"
New-NetFirewallRule -DisplayName SshCheck -Direction Inbound -Protocol TCP -LocalPort 2222 -Action Allow
```

Run it as SYSTEM, with the NetBIOS name in place of `NB`. Add `NB\checkadm` at the end of the arguments for E3 only.

```powershell
$run = "/c `"`"$env:ProgramFiles\SshCheck\SshCheck.exe`" `"$data\host_key`" NB > `"$data\server.log`" 2>&1`""
Register-ScheduledTask -TaskName SshCheck -Action (New-ScheduledTaskAction -Execute cmd.exe -Argument $run) `
    -Principal (New-ScheduledTaskPrincipal -UserId SYSTEM -LogonType ServiceAccount -RunLevel Highest) `
    -Settings (New-ScheduledTaskSettingsSet -ExecutionTimeLimit 0) -Force
Start-ScheduledTask SshCheck
```

`Stop-ScheduledTask SshCheck` may leave the server running; then end its `SshCheck.exe` process before the next start.

On the client, make a key with `ssh-keygen -t ecdsa -b 256 -f check_key` (Ed25519 is not supported). "Log in" below means
`ssh -p 2222 -l NB\check1 SERVER`, with `-i check_key` for a login by key.

## Start

- [ ] **A1** Start the task. Expected: `server.log` shows that the host started and no error.
- [ ] **A2** Stop, run `icacls "$env:ProgramFiles\SshCheck\SshCheck.dll" /grant "*S-1-5-32-545:M"`, start. Expected: it
  does not start, and the log names the file as not protected. Undo with `/remove:g "*S-1-5-32-545"`.
- [ ] **A3** The same with `/grant "*S-1-5-32-545:R"` on the host key. Expected: it does not start. Undo.
- [ ] **A4** While a session is open, run `tasklist /v /fi "IMAGENAME eq SshCheck.exe"`. Expected: processes of SYSTEM,
  `LOCAL SERVICE` and `NB\check1`.

## Accounts and passwords

- [ ] **B1** Log in by password, run `whoami`, `whoami /groups`, `cd`. Expected: `nb\check1`, its domain groups, its
  profile folder.
- [ ] **B2** Log in with `-l check1@gold-bull.in`. Expected: the same, and the audit lines name `NB\check1`.
- [ ] **B3** Log in with `-l check1`. Expected: refused, unless the server computer has a local account of that name.
- [ ] **B4** A wrong password. Expected: refused, not sooner than 4 seconds after it was sent.
- [ ] **B5** `check2`, in turn: disabled; "user must change password at next logon"; account expired; locked out.
  Expected: each is refused, by password and, once `check2` has a key file (see C1), by key. Restart the server between
  the states, so that the bound of B6 is not what refuses.
- [ ] **B6** Restart the server. Three wrong passwords for `check1`, then the right one. Expected: the right one is
  refused, the domain does not lock the account, and a login by key works. After 30 minutes, or a restart, the password
  works again.

## Login keys

- [ ] **C1** A new account has no profile folder until its first sign-in or password login. In a password session:
  `mkdir .ssh` and `echo PUBLIC-KEY-LINE>>.ssh\authorized_keys`. Log in by key. Expected: `whoami` says `nb\check1`.
- [ ] **C2** Run `dir \\gold-bull.in\SYSVOL` in a password session and in a key session. Expected: the first lists the
  share, the second is denied.
- [ ] **C3** `icacls .ssh\authorized_keys /grant *S-1-5-32-545:M`, then log in by key. Expected: refused, and an audit
  line says that the file can be written by `S-1-5-32-545`. Undo with `/remove:g *S-1-5-32-545`.
- [ ] **C4** Log in by key with `-l check1@gold-bull.in`. Expected: it works, as `NB\check1`.

## GSSAPI

- [ ] **D1** Signed in to the client as `check1`:
  `ssh -p 2222 -o GSSAPIAuthentication=yes -o PreferredAuthentications=gssapi-with-mic -l NB\check1 SERVER`. Expected:
  a session without a password. **Send the `GSSAPI principal=` line of the log**: the form Windows gives the principal is
  not known, and the program accepts `NB\check1` and `check1@gold-bull.in`.
- [ ] **D2** The same with `-l NB\check2`. Expected: refused.

## Administrators

`checkadm` needs a profile and a key file first: sign in to the server computer as `checkadm` once and create
`.ssh\authorized_keys` in its profile.

- [ ] **E1** Log in as `checkadm` by password and by key, with no name in the server's arguments. Expected: refused.
- [ ] **E2** Restart with `NB\checkadm` in the arguments. By password. Expected: refused.
- [ ] **E3** By key. Expected: it logs in. `whoami /groups` shows `BUILTIN\Administrators` for deny only and a medium or
  lower mandatory level; `whoami /priv` shows `SeChangeNotifyPrivilege` alone.

## Sessions

- [ ] **F1** An interactive shell: type commands, edit a line, resize the window. Expected: it behaves as a console.
- [ ] **F2** Start `ping -t 127.0.0.1`, then close the client window. Expected: no `ping.exe` of the account is left on the
  server after a few seconds.
- [ ] **F3** `check1` and `check2` logged in at once. Expected: each `whoami` names its own account, and
  `dir %SystemDrive%\Users\check2` is denied to `check1`.

## SFTP

`sftp -P 2222 -i check_key -o "User=NB\check1" SERVER`

- [ ] **G1** `pwd`, `ls -a`, `cd ..`, `put` and `get` a file. Expected: `/` is the profile folder and nothing above it is
  reached; `dir /q` on the server shows `check1` as owner of the uploaded file.
- [ ] **G2** In an elevated PowerShell on the server, make `locked` in the profile of `check1` and leave it to SYSTEM:

  ```powershell
  $acl = New-Object System.Security.AccessControl.DirectorySecurity
  $acl.SetSecurityDescriptorSddlForm('O:BAD:P(A;OICI;FA;;;SY)')
  Set-Acl $env:SystemDrive\Users\check1\locked $acl
  icacls $env:SystemDrive\Users\check1\locked
  ```

  Expected: `icacls` lists SYSTEM alone, and `ls locked` in SFTP is refused. **A listing here is a security fault.**
- [ ] **G3** In a shell, `mklink /J out C:\Windows`, then in SFTP `ls out`. Expected: refused.

## Forwarding

- [ ] **H1** Log in with `-L 8022:127.0.0.1:2222`, then on the client `ssh-keyscan -p 8022 127.0.0.1`. Expected: the key
  of the server.
- [ ] **H2** Log in with `-R 8023:127.0.0.1:2222`, then on the server `netstat -ano | findstr :8023` and `tasklist` for
  that process id. Expected: the listener belongs to a process of `check1`.
- [ ] **H3** With the client's agent running and holding a key, log in with `-A`, then `ssh-add -l`. Expected: the key of
  the client.
- [ ] **H4** Needs an X server on the client and an X program for Windows on the server. Log in with `-X`, run
  `echo %DISPLAY% %XAUTHORITY%`, then the program. Expected: `DISPLAY` is `127.0.0.1:` and a number, the file named by
  `XAUTHORITY` is under the temporary folder of `check1`, and the program's window opens on the client. Send which
  program and X server you used.
- [ ] **H5** While that session is open, log in as `check2` in a second window and run `type` on the file named by
  `XAUTHORITY` of `check1`. Expected: access is denied. **Reading it is a security fault.**

## Not covered here

Session resume and the publickey subsystem need the client of these libraries. A domain controller that cannot be
reached (the code then refuses every login of the domain), trusted domains and roaming profiles are untried too.

## What to send back

- For each item: passed, failed or not run.
- For a failure: what the client printed with `-vvv`, and `server.log`.
- Once: the Windows version of server and client, `ssh -V`, `dotnet --version`, and the commit of the clone.

Replace account, domain-short and machine names, addresses and security identifiers before you send anything.

## Clean up

Stop the server, then `Unregister-ScheduledTask SshCheck`, `Remove-NetFirewallRule -DisplayName SshCheck`, remove both
`SshCheck` folders, and delete the three accounts and their profiles.
