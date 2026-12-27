# GoldBull.Berth.Modules.Mailpit

A throwaway Mailpit container for tests, a mail server that keeps every message instead of delivering it. The package is
built on `GoldBull.Berth` and is based on a modified copy of the Mailpit module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
MailpitContainer mailpit = new MailpitBuilder("axllent/mailpit:v1.30").Build();

await mailpit.StartAsync(cancellationToken);

ushort smtpPort = mailpit.SmtpPort;
string webAddress = mailpit.GetWebAddress();
```

Send mail to `mailpit.Hostname` and `SmtpPort`, and read it through the HTTP API at the web address.
`WithSmtpAuthCredentials` requires a user name and password for SMTP, over TLS with a self-signed certificate unless you
allow insecure authentication. The web interface and the API have no authentication, so use the container for tests only.
A container engine with the `docker` command line has to be installed.

**Licence:** the image is not covered by the licence of this package. Mailpit is published under the MIT License.
