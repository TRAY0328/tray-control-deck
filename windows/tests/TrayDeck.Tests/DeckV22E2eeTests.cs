using System.Security.Cryptography;
using System.Text;
using TrayDeck.Core.Security;

namespace TrayDeck.Tests;

/// <summary>v2.2.0: X25519 (RFC 7748 vectors) and the E2EE handshake/frame cipher that guards every remote frame.</summary>
public sealed class DeckV22E2eeTests
{
    private static byte[] Hex(string s) => Convert.FromHexString(s.Replace(" ", "").Replace("\n", ""));
    private static string H(byte[] b) => Convert.ToHexStringLower(b);

    [Fact(DisplayName = "V22 X25519 RFC 7748 §5.2 벡터 1")]
    public void Rfc7748Vector1()
    {
        var k = Hex("a546e36bf0527c9d3b16154b82465edd62144c0ac1fc5a18506a2244ba449ac4");
        var u = Hex("e6db6867583030db3594c1a424b15f7c726624ec26b3353b10a903a6d0ab1c4c");
        var expected = Hex("c3da55379de9c6908e94ea4df28d084f32eccf03491c71f754b4075577a28552");
        Assert.Equal(H(expected), H(X25519.ScalarMult(k, u)));
    }

    [Fact(DisplayName = "V22 X25519 RFC 7748 §5.2 벡터 2")]
    public void Rfc7748Vector2()
    {
        var k = Hex("4b66e9d4d1b4673c5ad22691957d6af5c11b6421e0ea01d42ca4169e7918ba0d");
        var u = Hex("e5210f12786811d3f4b7959d0538ae2c31dbe7106fc03c3efc4cd549c715a493");
        var expected = Hex("95cbde9476e8907d7aade45cb4b873f88b595a68799fa152e6f8f7647aac7957");
        Assert.Equal(H(expected), H(X25519.ScalarMult(k, u)));
    }

    [Fact(DisplayName = "V22 X25519 공개키·공유비밀 (RFC 7748 §6.1)")]
    public void Rfc7748KeyAgreement()
    {
        var alice = Hex("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a");
        var bob = Hex("5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb");
        Assert.Equal("8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a", H(X25519.PublicKey(alice)));
        Assert.Equal("de9edb7d7b7dc1b4d35b61c2ece435373f8343c85b78674dadfc7e146f882b4f", H(X25519.PublicKey(bob)));
        const string shared = "4a5d9d5ba4ce2de1728e3bf480350f25e07e21c947d19e3376f09b3c1e161742";
        Assert.Equal(shared, H(X25519.ScalarMult(alice, X25519.PublicKey(bob))));
        Assert.Equal(shared, H(X25519.ScalarMult(bob, X25519.PublicKey(alice))));
    }

    [Fact(DisplayName = "V22 X25519 반복 스칼라곱 (RFC 7748 §5.2 1,000회)")]
    public void Rfc7748Iterated()
    {
        var k = X25519.BasePoint.ToArray();
        var u = X25519.BasePoint.ToArray();
        for (int i = 0; i < 1000; i++)
        {
            var r = X25519.ScalarMult(k, u);
            u = k;
            k = r;
        }
        Assert.Equal("684cf59ba83309552800ef566f2f4d3c1c3887c49360e3875f2eb94d99532c51", H(k));
    }

    [Fact(DisplayName = "V22 E2EE 핸드셰이크 — 양쪽 키·지문·SAS·확인코드 일치")]
    public void HandshakeAgrees()
    {
        var psk = E2eeSuite.Psk("device-token-abc", RandomNumberGenerator.GetBytes(32));
        var client = E2eeHandshake.Client(psk, "host-1", "dev-1");
        var server = E2eeHandshake.Server(psk, "host-1", "dev-1");
        var offer = client.ClientOffer();
        var reply = server.ServerReply(offer);
        var confirm = client.ClientConfirm(reply);
        server.ServerVerify(confirm);
        Assert.True(client.Complete);
        Assert.True(server.Complete);
        Assert.Equal(client.Fingerprint, server.Fingerprint);
        Assert.Equal(client.Sas, server.Sas);
        var cs = client.Finish();
        var ss = server.Finish();
        Assert.Equal(cs.ConfirmationCode(), ss.ConfirmationCode());
        Assert.Equal(cs.Fingerprint, ss.Fingerprint);
    }

    [Fact(DisplayName = "V22 E2EE 프레임 — 양방향 암복호, 평문 흔적 없음, 순서 뒤바뀜 허용")]
    public void FramesRoundTrip()
    {
        var (c, s) = Pair();
        var plain = Encoding.UTF8.GetBytes("{\"type\":\"action.invoke\",\"body\":{\"tileId\":\"main-mic\"}}");
        var (seq1, f1) = c.Seal(plain);
        var (seq2, f2) = c.Seal(plain);
        Assert.Equal(seq1 + 1, seq2);
        // deliver out of order within the window
        Assert.Equal(plain, s.Open(f2, out var e2));
        Assert.Equal(plain, s.Open(f1, out var e1));
        Assert.Null(e1); Assert.Null(e2);
        Assert.DoesNotContain("action.invoke", Encoding.Latin1.GetString(f1));
        var back = s.Seal(Encoding.UTF8.GetBytes("pong"));
        Assert.Equal("pong", Encoding.UTF8.GetString(c.Open(back.payload, out _)));
        Assert.Equal(2, s.Received);
        Assert.Equal(1, c.Received);
    }

    [Fact(DisplayName = "V22 E2EE — 재전송(replay) 차단")]
    public void ReplayRejected()
    {
        var (c, s) = Pair();
        var (_, f) = c.Seal(Encoding.UTF8.GetBytes("hello"));
        Assert.NotEmpty(s.Open(f, out _));
        Assert.Equal(0, s.Open(f, out var err).Length);
        Assert.Equal("E2EE_REPLAY", err);
        Assert.Equal(1, s.ReplayRejected);
    }

    [Fact(DisplayName = "V22 E2EE — 변조된 암호문·카운터 차단")]
    public void TamperRejected()
    {
        var (c, s) = Pair();
        var (_, f) = c.Seal(Encoding.UTF8.GetBytes("run macro"));
        var bad = f.ToArray();
        bad[20] ^= 0x01;
        Assert.Equal(0, s.Open(bad, out var err).Length);
        Assert.Equal("E2EE_AUTH_FAILED", err);

        var (_, f2) = c.Seal(Encoding.UTF8.GetBytes("run macro 2"));
        var movedCounter = f2.ToArray();
        movedCounter[11] ^= 0x02; // the counter is authenticated: a moved frame is never accepted
        Assert.Equal(0, s.Open(movedCounter, out var err2).Length);
        Assert.StartsWith("E2EE_", err2);
        Assert.True(s.TamperRejected >= 2);
    }

    [Fact(DisplayName = "V22 E2EE — 다른 페어링 키로는 증명이 통과하지 않는다(중계자 MITM 차단)")]
    public void WrongPskDetected()
    {
        var psk1 = E2eeSuite.Psk("token", RandomNumberGenerator.GetBytes(32));
        var psk2 = E2eeSuite.Psk("token", RandomNumberGenerator.GetBytes(32));
        var client = E2eeHandshake.Client(psk1, "host", "dev");
        var server = E2eeHandshake.Server(psk2, "host", "dev");
        var reply = server.ServerReply(client.ClientOffer());
        var ex = Assert.Throws<E2eeException>(() => client.ClientConfirm(reply));
        Assert.Equal("E2EE_PROOF_FAILED", ex.Code);
    }

    [Fact(DisplayName = "V22 E2EE — 중계자는 서버 역할을 흉내내도 증명을 만들 수 없다(지문·SAS 불일치)")]
    public void RelayCannotImpersonateServer()
    {
        var psk = E2eeSuite.Psk("token", RandomNumberGenerator.GetBytes(32));
        var client = E2eeHandshake.Client(psk, "host", "dev");
        var real = E2eeHandshake.Server(psk, "host", "dev");
        var offer = client.ClientOffer();
        var reply = real.ServerReply(offer);
        // A relay without the pairing secret answers with its own ephemeral key; its proof cannot verify.
        var relay = E2eeHandshake.Server(E2eeSuite.Psk("token", RandomNumberGenerator.GetBytes(32)), "host", "dev");
        var forged = relay.ServerReply(offer);
        Assert.Throws<E2eeException>(() => client.ClientConfirm(forged));
        // A second honest server produces a different key pair, so the fingerprints differ (no replayable handshake).
        var other = E2eeHandshake.Server(psk, "host", "dev");
        var otherReply = other.ServerReply(offer);
        Assert.NotEqual(reply, otherReply);
        // The genuine reply still verifies.
        client.ClientConfirm(reply);
        Assert.True(client.Complete);
    }

    [Fact(DisplayName = "V22 E2EE — P-256 ECDH 솔트(안드로이드 10/11 호환)도 같은 프레임 암호를 만든다")]
    public void P256HandshakeWorks()
    {
        var psk = E2eeSuite.Psk("token", RandomNumberGenerator.GetBytes(32));
        var client = E2eeHandshake.Client(psk, "host", "dev", E2eeSuite.P256Suite);
        var server = E2eeHandshake.Server(psk, "host", "dev", E2eeSuite.P256Suite);
        var offer = client.ClientOffer();
        Assert.Equal(E2eeSuite.P256Suite, E2eeSuite.SuiteInOffer(offer));
        Assert.Equal(65, E2eeHandshake.FromB64(System.Text.Json.Nodes.JsonNode.Parse(offer)!["epk"]!.ToString()).Length);
        var reply = server.ServerReply(offer);
        var confirm = client.ClientConfirm(reply);
        server.ServerVerify(confirm);
        var cs = client.Finish();
        var ss = server.Finish();
        Assert.Equal(cs.Fingerprint, ss.Fingerprint);
        var (_, f) = cs.Seal(Encoding.UTF8.GetBytes("ping"));
        Assert.Equal("ping", Encoding.UTF8.GetString(ss.Open(f, out _)));
        Assert.Equal(cs.ConfirmationCode(), ss.ConfirmationCode());
    }

    [Fact(DisplayName = "V22 E2EE — PSK는 기기 토큰+솔트에서 유도되고 솔트가 다르면 달라진다")]
    public void PskDerivation()
    {
        var salt = RandomNumberGenerator.GetBytes(32);
        var a = E2eeSuite.Psk("token-1", salt);
        var b = E2eeSuite.Psk("token-1", salt);
        var c = E2eeSuite.Psk("token-1", RandomNumberGenerator.GetBytes(32));
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Equal(32, a.Length);
    }

    private static (E2eeSession client, E2eeSession server) Pair()
    {
        var psk = E2eeSuite.Psk("token", RandomNumberGenerator.GetBytes(32));
        var client = E2eeHandshake.Client(psk, "host", "dev");
        var server = E2eeHandshake.Server(psk, "host", "dev");
        var reply = server.ServerReply(client.ClientOffer());
        var confirm = client.ClientConfirm(reply);
        server.ServerVerify(confirm);
        return (client.Finish(), server.Finish());
    }
}
