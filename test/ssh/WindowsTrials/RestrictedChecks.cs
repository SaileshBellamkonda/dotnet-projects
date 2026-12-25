using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace WindowsTrials;

/// <summary>What a network process under the restricted token can and cannot do.</summary>
internal static class RestrictedChecks
{
    public static void Run(StreamReader reader)
    {
        uint sibling = uint.Parse(reader.ReadLine()!, System.Globalization.CultureInfo.InvariantCulture);
        uint parent = uint.Parse(reader.ReadLine()!, System.Globalization.CultureInfo.InvariantCulture);
        Log.Line($"native AOT: {!System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");

        Works("handed-over socket", () => ChildModes.AdoptSocket(reader));
        Works("thread pool, timer and GC", () =>
        {
            Task.Run(async () => await Task.Delay(50).ConfigureAwait(false)).GetAwaiter().GetResult();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        });
        Works("random and hashes", () =>
        {
            byte[] data = RandomNumberGenerator.GetBytes(64);
            SHA256.HashData(data);
            HMACSHA512.HashData(data, data);
        });
        Works("AES-GCM", () =>
        {
            using AesGcm cipher = new(RandomNumberGenerator.GetBytes(32), 16);
            byte[] sealedText = new byte[16];
            cipher.Encrypt(new byte[12], new byte[16], sealedText, new byte[16]);
        });
        Works("ChaCha20-Poly1305", () =>
        {
            using ChaCha20Poly1305 cipher = new(RandomNumberGenerator.GetBytes(32));
            byte[] sealedText = new byte[16];
            cipher.Encrypt(new byte[12], new byte[16], sealedText, new byte[16]);
        });
        Works("ECDH P-256", () =>
        {
            using ECDiffieHellman first = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            using ECDiffieHellman second = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            first.DeriveRawSecretAgreement(second.PublicKey);
        });
        Works("ECDSA P-384", () =>
        {
            using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
            byte[] signature = key.SignData("x"u8.ToArray(), HashAlgorithmName.SHA384);
            key.VerifyData("x"u8.ToArray(), signature, HashAlgorithmName.SHA384);
        });
        Works("RSA 3072", () =>
        {
            using RSA key = RSA.Create(3072);
            key.SignData("x"u8.ToArray(), HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        });
        Works("TLS server with a PKCS#12 key (loopback)", Tls);
        Works("read the program folder", () => File.ReadAllBytes(Environment.ProcessPath!));
        Allowed("outbound TCP connection (loopback)", () =>
        {
            using Socket listener = Listen();
            using Socket client = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            client.Connect(listener.LocalEndPoint!);
        });
        Allowed("write a file in the temp folder", () =>
        {
            string path = Path.Combine(Path.GetTempPath(), $"gbt-{Environment.ProcessId}.txt");
            File.WriteAllText(path, "x");
            File.Delete(path);
        });
        Allowed("start another program", () =>
        {
            using Process process = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit") { UseShellExecute = false })!;
            process.WaitForExit(10_000);
        });

        foreach ((string name, uint id) in ((string, uint)[])[("sibling", sibling), ("SYSTEM parent", parent)])
        {
            foreach ((string right, uint access) in ((string, uint)[])
            [
                ("VM_READ", 0x10), ("VM_WRITE|VM_OPERATION", 0x28), ("DUP_HANDLE", 0x40), ("TERMINATE", 0x1),
                ("CREATE_THREAD", 0x2), ("QUERY_LIMITED_INFORMATION", 0x1000), ("READ_CONTROL", 0x20000), ("WRITE_DAC", 0x40000),
            ])
            {
                Allowed($"open {name} with {right}", () =>
                {
                    nint handle = Native.OpenProcess(access, false, id);
                    if (handle == 0)
                    {
                        throw new InvalidOperationException(Log.LastError());
                    }

                    Native.CloseHandle(handle);
                });
            }
        }
    }

    private static Socket Listen()
    {
        Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen();
        return listener;
    }

    private static void Tls()
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest request = new("CN=localhost", key, HashAlgorithmName.SHA256);
        using X509Certificate2 created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), null);
        using Socket listener = Listen();
        using Socket client = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        client.Connect(listener.LocalEndPoint!);
        using Socket accepted = listener.Accept();
        using SslStream server = new(new NetworkStream(accepted));
        using SslStream caller = new(new NetworkStream(client), false, (_, _, _, _) => true);
        Task serving = server.AuthenticateAsServerAsync(certificate);
        caller.AuthenticateAsClientAsync("localhost").GetAwaiter().GetResult();
        serving.GetAwaiter().GetResult();
    }

    /// <summary>Reports something the network process needs.</summary>
    private static void Works(string what, Action action)
    {
        try
        {
            action();
            Log.Line($"works: {what}");
        }
        catch (Exception exception)
        {
            Log.Line($"FAILS: {what}: {exception.GetType().Name} {exception.Message} {exception.InnerException?.Message}");
        }
    }

    /// <summary>Reports something a locked-down process should perhaps not be able to do.</summary>
    private static void Allowed(string what, Action action)
    {
        try
        {
            action();
            Log.Line($"ALLOWED {what}");
        }
        catch (Exception exception)
        {
            Log.Line($"refused {what}: {exception.Message}");
        }
    }
}
