// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using DotNet.Testcontainers.Images;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// vsftpd with implicit TLS. It has no MLSD and no MLST, it takes a data connection only with the TLS session of the control connection, and it
/// follows a link that is uploaded to.
/// </summary>
/// <remarks>
/// There is no official image, so one is built from Alpine with its package of vsftpd and kept between runs under a name made of its
/// Dockerfile; building needs the network for <c>apk add</c>.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class VsftpdFixture : FtpServerFixture
{
	// Alpine 3.22, pinned by digest, and vsftpd 3.0.5 of its repository (GPL-2.0-only). The image is built and run, never redistributed.
	private const string DOCKERFILE = """
		FROM alpine:3.22@sha256:49340b346798875b5592e5d420241f2f9cfba5f47e62ebb1446a1b34734e898f
		RUN apk add --no-cache 'vsftpd~=3.0.5'

		""";

	private const string CERTIFICATE_FILE = "/etc/server.pem";
	private const string KEY_FILE = "/etc/server.key";
	private const string CONFIGURATION_FILE = "/etc/test.conf";

	/// <summary>Gets the file in which the server records the commands it was sent and its replies.</summary>
	internal const string LOG_FILE = "/var/log/vsftpd.log";

	internal override string Tls => "Implicit";

	private protected override async Task<ContainerBuilder> ServerAsync(int first, int last, CancellationToken cancellationToken)
	{
		string configuration = $"""
			listen=YES
			background=NO
			anonymous_enable=NO
			local_enable=YES
			write_enable=YES
			chroot_local_user=YES
			allow_writeable_chroot=YES
			seccomp_sandbox=NO
			pasv_min_port={first}
			pasv_max_port={last}
			pasv_address=127.0.0.1
			ssl_enable=YES
			implicit_ssl=YES
			ssl_ciphers=HIGH
			force_local_logins_ssl=YES
			force_local_data_ssl=YES
			require_ssl_reuse=YES
			rsa_cert_file={CERTIFICATE_FILE}
			rsa_private_key_file={KEY_FILE}
			log_ftp_protocol=YES
			xferlog_enable=YES
			xferlog_std_format=NO
			vsftpd_log_file={LOG_FILE}

			""";

		// Not as the first process of the container, where vsftpd crashes
		string start = $"""
			adduser -D -h /data {USER} && echo '{USER}:{Password}' | chpasswd && mkdir -p /var/run/vsftpd &&
			vsftpd {CONFIGURATION_FILE} & wait $!
			""";

		return new ContainerBuilder(await BuildImageAsync(cancellationToken).ConfigureAwait(false))
			.WithResourceMapping(Encoding.ASCII.GetBytes(CertificatePem), FilePath.Of(CERTIFICATE_FILE))
			.WithResourceMapping(Encoding.ASCII.GetBytes(KeyPem), FilePath.Of(KEY_FILE))
			.WithResourceMapping(Encoding.ASCII.GetBytes(configuration.ReplaceLineEndings("\n")), FilePath.Of(CONFIGURATION_FILE))
			.WithEntrypoint("sh", "-c")
			.WithCommand(start.ReplaceLineEndings("\n"));
	}

	private static async Task<IImage> BuildImageAsync(CancellationToken cancellationToken)
	{
		string dockerfile = DOCKERFILE.ReplaceLineEndings("\n");
		string tag = "goldbull-it-vsftpd:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(dockerfile)))[..12];
		string directory = Directory.CreateTempSubdirectory("goldbull-vsftpd-image-").FullName;
		try
		{
			await File.WriteAllTextAsync(Path.Combine(directory, "Dockerfile"), dockerfile, cancellationToken).ConfigureAwait(false);
			IFutureDockerImage image = new ImageFromDockerfileBuilder()
				.WithName(tag)
				.WithDockerfileDirectory(directory)
				.WithDockerfile("Dockerfile")
				.WithDeleteIfExists(false)
				.WithCleanUp(false)
				.Build();
			await image.CreateAsync(cancellationToken).ConfigureAwait(false);
			return image;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
