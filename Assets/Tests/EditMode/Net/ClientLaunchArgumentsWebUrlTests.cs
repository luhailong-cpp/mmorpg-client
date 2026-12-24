using MmorpgClient.Core;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Net
{
    public sealed class ClientLaunchArgumentsWebUrlTests
    {
        [Test]
        public void ParseQueryValue_ExtractsDecodedValuesCaseInsensitively()
        {
            const string url = "http://127.0.0.1:18101/?gateway=origin&Account=dev_pvp01&password=123%20456#section";
            Assert.That(ClientLaunchArguments.ParseQueryValue(url, "gateway"), Is.EqualTo("origin"));
            Assert.That(ClientLaunchArguments.ParseQueryValue(url, "account"), Is.EqualTo("dev_pvp01"));
            Assert.That(ClientLaunchArguments.ParseQueryValue(url, "password"), Is.EqualTo("123 456"));
            Assert.That(ClientLaunchArguments.ParseQueryValue(url, "missing"), Is.Null);
        }

        [Test]
        public void ResolveWebUrlGateway_SupportsOriginExplicitAndLoopbackDefault()
        {
            Assert.That(
                ClientLaunchArguments.ResolveWebUrlGateway("http://127.0.0.1:18101/?gateway=origin&account=dev_pvp01"),
                Is.EqualTo("http://127.0.0.1:18101"));
            Assert.That(
                ClientLaunchArguments.ResolveWebUrlGateway("http://127.0.0.1:18102/?gateway=http%3A%2F%2F127.0.0.1%3A8081%2F"),
                Is.EqualTo("http://127.0.0.1:8081"));
            Assert.That(
                ClientLaunchArguments.ResolveWebUrlGateway("http://127.0.0.1:18103/"),
                Is.EqualTo("http://127.0.0.1:18103"));
            Assert.That(
                ClientLaunchArguments.ResolveWebUrlGateway("https://game.example.com/play"),
                Is.Null);
        }
    }
}
