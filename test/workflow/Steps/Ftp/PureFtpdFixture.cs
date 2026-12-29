// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>pure-ftpd with explicit TLS, which it demands on the control connection and on every data connection; it has MLSD and MLST.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class PureFtpdFixture : FtpServerFixture
{
	// Pure-FTPd 1.0.53 (its COPYING names no licence: an ISC-style permission grant, with BSD files bundled) as Instrumentisto packages it
	// (sources under the Blue Oak Model License 1.0.0), pinned by digest. The image is run in tests only, never redistributed.
	private const string IMAGE = "instrumentisto/pure-ftpd:1.0.53-r1@sha256:4c0e335290091a4047ae26bb75a2e5603aff0948f3f9e17b8c87736de31640b5";

	private const string PEM_FILE = "/etc/ssl/private/pure-ftpd.pem";

	internal override string Tls => "Explicit";

	private protected override Task<ContainerBuilder> ServerAsync(int first, int last, CancellationToken cancellationToken)
	{
		// The account is a virtual one, locked into /data. -Y 3 refuses a control or a data connection in the clear
		string start = $"""
			adduser -D -h /data {USER} && mkdir -p /data && chown {USER} /data &&
			printf '%s\n%s\n' {Password} {Password} | pure-pw useradd {USER} -f /etc/pure.passwd -u {USER} -d /data >/dev/null &&
			pure-pw mkdb /etc/pure.pdb -f /etc/pure.passwd &&
			chmod 600 {PEM_FILE} &&
			exec pure-ftpd -l puredb:/etc/pure.pdb -E -j -u 100 -p {first}:{last} -P 127.0.0.1 -Y 3
			""";

		return Task.FromResult(new ContainerBuilder(IMAGE)
			.WithResourceMapping(Encoding.ASCII.GetBytes(KeyPem + CertificatePem), FilePath.Of(PEM_FILE))
			.WithEntrypoint("sh", "-c")
			.WithCommand(start.ReplaceLineEndings("\n")));
	}
}
