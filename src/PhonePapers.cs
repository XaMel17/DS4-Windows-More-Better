using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace MoreBetter
{
    // The certificate of the protected page. This PC signs it itself, so the browser of the phone asks its owner once.
    static class PhonePapers
    {
        const int Days = 820, LeastDays = 30; // an iPhone refuses those that last longer
        const string File = "phone.pfx";

        // Kept, so that the answer given on the phone stays good. Only this user of Windows can read it.
        public static X509Certificate2 Of(string folder, Func<List<string>> addresses)
        {
            var path = Path.Combine(folder, File);
            try
            {
                var kept = Open(ProtectedData.Unprotect(System.IO.File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser));
                if (kept.HasPrivateKey && kept.NotAfter > DateTime.Now.AddDays(LeastDays)) return kept;
            }
            catch (Exception e) { if (!(e is IOException || e is CryptographicException || e is UnauthorizedAccessException)) throw; }
            var made = Pack(addresses());
            try { System.IO.File.WriteAllBytes(path, ProtectedData.Protect(made, null, DataProtectionScope.CurrentUser)); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; } // the phone will ask again next time
            return Open(made);
        }

        public static X509Certificate2 Make(IEnumerable<string> addresses) { return Open(Pack(addresses)); }

        // Windows only lends a key to a protected line once it has been written, then read again.
        static X509Certificate2 Open(byte[] packed) { return new X509Certificate2(packed); }

        static byte[] Pack(IEnumerable<string> addresses)
        {
            using (var key = RSA.Create(2048))
            {
                var asked = new CertificateRequest("CN=DS4 Windows More Better", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                var names = new SubjectAlternativeNameBuilder();
                foreach (var a in addresses.Concat(new[] { "127.0.0.1" }).Distinct()) names.AddIpAddress(IPAddress.Parse(a));
                asked.CertificateExtensions.Add(names.Build());
                asked.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
                asked.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
                asked.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
                using (var made = asked.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(Days))) return made.Export(X509ContentType.Pfx);
            }
        }
    }
}
