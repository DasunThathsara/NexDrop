using System.Text.Json.Nodes;
using Org.BouncyCastle.Crypto.Agreement.JPake;
using BigInteger = Org.BouncyCastle.Math.BigInteger;

namespace NexDrop;

// Serialization and transport adapter for Bouncy Castle's J-PAKE implementation.
// Binding the server participant ID to the full TLS certificate prevents relaying
// the PIN exchange onto a connection with a different server certificate.
public static class PinPairing
{
    public static async Task Server(Stream stream, string pin, string certificateHash, CancellationToken ct)
    {
        var participant = new JPakeParticipant("server:" + certificateHash, pin.ToCharArray());
        await TransferEngine.WriteJson(stream, Encode(participant.CreateRound1PayloadToSend()), ct);
        participant.ValidateRound1PayloadReceived(Round1(await TransferEngine.ReadJson(stream, ct), null));
        await TransferEngine.WriteJson(stream, Encode(participant.CreateRound2PayloadToSend()), ct);
        participant.ValidateRound2PayloadReceived(Round2(await TransferEngine.ReadJson(stream, ct)));
        var key = participant.CalculateKeyingMaterial();
        await TransferEngine.WriteJson(stream, Encode(participant.CreateRound3PayloadToSend(key)), ct);
        participant.ValidateRound3PayloadReceived(Round3(await TransferEngine.ReadJson(stream, ct)), key);
    }
    public static async Task Client(Stream stream, string pin, string certificateHash, CancellationToken ct)
    {
        var first = await TransferEngine.ReadJson(stream, ct);
        if (first["error"] is JsonNode error) throw new IOException(error.GetValue<string>());
        var participant = new JPakeParticipant("client:" + Guid.NewGuid().ToString("N"), pin.ToCharArray());
        var ownFirst = participant.CreateRound1PayloadToSend();
        participant.ValidateRound1PayloadReceived(Round1(first, "server:" + certificateHash));
        await TransferEngine.WriteJson(stream, Encode(ownFirst), ct);
        var ownSecond = participant.CreateRound2PayloadToSend();
        participant.ValidateRound2PayloadReceived(Round2(await TransferEngine.ReadJson(stream, ct)));
        await TransferEngine.WriteJson(stream, Encode(ownSecond), ct);
        var key = participant.CalculateKeyingMaterial();
        var ownThird = participant.CreateRound3PayloadToSend(key);
        participant.ValidateRound3PayloadReceived(Round3(await TransferEngine.ReadJson(stream, ct)), key);
        await TransferEngine.WriteJson(stream, Encode(ownThird), ct);
    }
    static string Id(JsonObject p)
    {
        string id = p["id"]?.GetValue<string>() ?? "";
        if (id.Length is < 1 or > 100) throw new IOException("Invalid pairing message."); return id;
    }
    static BigInteger Number(JsonNode? n)
    {
        string value = n?.GetValue<string>() ?? "";
        if (!System.Text.RegularExpressions.Regex.IsMatch(value, "^-?[0-9a-f]{1,1024}$")) throw new IOException("Invalid pairing number.");
        return new BigInteger(value, 16);
    }
    static BigInteger[] Proof(JsonNode? node)
    {
        if (node is not JsonArray a || a.Count != 2) throw new IOException("Invalid pairing proof."); return [Number(a[0]), Number(a[1])];
    }
    static JPakeRound1Payload Round1(JsonObject p, string? expectedId)
    {
        string id = Id(p); if (expectedId != null && id != expectedId) throw new IOException("Pairing does not match the encrypted connection.");
        if (expectedId == null && !id.StartsWith("client:", StringComparison.Ordinal)) throw new IOException("Invalid pairing participant.");
        return new(id, Number(p["gx1"]), Number(p["gx2"]), Proof(p["kp1"]), Proof(p["kp2"]));
    }
    static JPakeRound2Payload Round2(JsonObject p) => new(Id(p), Number(p["a"]), Proof(p["kp"]));
    static JPakeRound3Payload Round3(JsonObject p) => new(Id(p), Number(p["mac"]));
    static object Encode(JPakeRound1Payload p) => new { id = p.ParticipantId, gx1 = p.Gx1.ToString(16), gx2 = p.Gx2.ToString(16), kp1 = p.KnowledgeProofForX1.Select(n => n.ToString(16)).ToArray(), kp2 = p.KnowledgeProofForX2.Select(n => n.ToString(16)).ToArray() };
    static object Encode(JPakeRound2Payload p) => new { id = p.ParticipantId, a = p.A.ToString(16), kp = p.KnowledgeProofForX2s.Select(n => n.ToString(16)).ToArray() };
    static object Encode(JPakeRound3Payload p) => new { id = p.ParticipantId, mac = p.MacTag.ToString(16) };
}
