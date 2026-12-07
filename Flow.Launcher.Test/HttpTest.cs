using NUnit.Framework;
using NUnit.Framework.Legacy;
using System;
using System.Net;
using Flow.Launcher.Infrastructure.UserSettings;
using Flow.Launcher.Infrastructure.Http;

namespace Flow.Launcher.Test
{
    [TestFixture]
    class HttpTest
    {
        [Test]
        public void GivenHttpProxy_WhenUpdated_ThenWebProxyShouldAlsoBeUpdatedToTheSame()
        {
            HttpProxy proxy = new HttpProxy();
            Http.Proxy = proxy;

            proxy.Enabled = true;
            proxy.Server = "127.0.0.1";
            ClassicAssert.AreEqual(Http.WebProxy.Address, new Uri($"http://{proxy.Server}:{proxy.Port}"));
            ClassicAssert.IsNull(Http.WebProxy.Credentials);

            proxy.UserName = "test";
            ClassicAssert.NotNull(Http.WebProxy.Credentials);
            ClassicAssert.AreEqual(Http.WebProxy.Credentials.GetCredential(Http.WebProxy.Address, "Basic").UserName, proxy.UserName);
            ClassicAssert.AreEqual(Http.WebProxy.Credentials.GetCredential(Http.WebProxy.Address, "Basic").Password, "");

            proxy.Password = "test password";
            ClassicAssert.AreEqual(Http.WebProxy.Credentials.GetCredential(Http.WebProxy.Address, "Basic").Password, proxy.Password);
        }

        [Test]
        public void GivenHttpInitialized_WhenCheckingSecurityProtocol_ThenLegacyTlsVersionsAreNotEnabled()
        {
            _ = Http.WebProxy;

#pragma warning disable SYSLIB0014 // ServicePointManager is intentionally inspected for legacy WebRequest/Squirrel consumers.
#pragma warning disable SYSLIB0039 // Explicitly verifying deprecated TLS 1.0/1.1 flags are not enabled.
            Assert.That(ServicePointManager.SecurityProtocol.HasFlag(SecurityProtocolType.Tls), Is.False);
            Assert.That(ServicePointManager.SecurityProtocol.HasFlag(SecurityProtocolType.Tls11), Is.False);
#pragma warning restore SYSLIB0039
            Assert.That(ServicePointManager.SecurityProtocol.HasFlag(SecurityProtocolType.Tls12), Is.True);
            Assert.That(
                ServicePointManager.SecurityProtocol.HasFlag(SecurityProtocolType.Tls13),
                Is.EqualTo(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)));
#pragma warning restore SYSLIB0014
        }
    }
}
