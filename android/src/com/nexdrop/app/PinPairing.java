package com.nexdrop.app;

import org.bouncycastle.crypto.agreement.jpake.*;
import org.json.*;
import java.math.BigInteger;
import java.io.*;
import java.util.UUID;

// Transport adapter for Bouncy Castle J-PAKE. The full TLS certificate hash is
// included in the authenticated server participant ID on both endpoints.
public final class PinPairing {
    public static void server(InputStream input, OutputStream output, String pin, String certificateHash) throws Exception {
        JPAKEParticipant participant = new JPAKEParticipant("server:" + certificateHash, pin.toCharArray());
        TransferEngine.writeJson(output, encode(participant.createRound1PayloadToSend()));
        participant.validateRound1PayloadReceived(round1(TransferEngine.readJson(input), null));
        TransferEngine.writeJson(output, encode(participant.createRound2PayloadToSend()));
        participant.validateRound2PayloadReceived(round2(TransferEngine.readJson(input)));
        BigInteger key = participant.calculateKeyingMaterial();
        TransferEngine.writeJson(output, encode(participant.createRound3PayloadToSend(key)));
        participant.validateRound3PayloadReceived(round3(TransferEngine.readJson(input)), key);
    }
    public static void client(InputStream input, OutputStream output, String pin, String certificateHash) throws Exception {
        JSONObject first = TransferEngine.readJson(input);
        if (first.has("error")) throw new IOException(first.getString("error"));
        JPAKEParticipant participant = new JPAKEParticipant("client:" + UUID.randomUUID().toString(), pin.toCharArray());
        JPAKERound1Payload ownFirst = participant.createRound1PayloadToSend();
        participant.validateRound1PayloadReceived(round1(first, "server:" + certificateHash));
        TransferEngine.writeJson(output, encode(ownFirst));
        JPAKERound2Payload ownSecond = participant.createRound2PayloadToSend();
        participant.validateRound2PayloadReceived(round2(TransferEngine.readJson(input)));
        TransferEngine.writeJson(output, encode(ownSecond));
        BigInteger key = participant.calculateKeyingMaterial();
        JPAKERound3Payload ownThird = participant.createRound3PayloadToSend(key);
        participant.validateRound3PayloadReceived(round3(TransferEngine.readJson(input)), key);
        TransferEngine.writeJson(output, encode(ownThird));
    }
    private static String id(JSONObject p) throws Exception { String value = p.getString("id"); if (value.length() < 1 || value.length() > 100) throw new IOException("Invalid pairing message."); return value; }
    private static BigInteger number(String value) throws Exception { if (!value.matches("-?[0-9a-f]{1,1024}")) throw new IOException("Invalid pairing number."); return new BigInteger(value, 16); }
    private static BigInteger[] proof(JSONArray p) throws Exception { if (p.length() != 2) throw new IOException("Invalid pairing proof."); return new BigInteger[] { number(p.getString(0)), number(p.getString(1)) }; }
    private static JPAKERound1Payload round1(JSONObject p, String expectedId) throws Exception {
        String participantId = id(p);
        if (expectedId != null && !expectedId.equals(participantId)) throw new IOException("Pairing does not match the encrypted connection.");
        if (expectedId == null && !participantId.startsWith("client:")) throw new IOException("Invalid pairing participant.");
        return new JPAKERound1Payload(participantId, number(p.getString("gx1")), number(p.getString("gx2")), proof(p.getJSONArray("kp1")), proof(p.getJSONArray("kp2")));
    }
    private static JPAKERound2Payload round2(JSONObject p) throws Exception { return new JPAKERound2Payload(id(p), number(p.getString("a")), proof(p.getJSONArray("kp"))); }
    private static JPAKERound3Payload round3(JSONObject p) throws Exception { return new JPAKERound3Payload(id(p), number(p.getString("mac"))); }
    private static JSONArray proof(BigInteger[] values) { JSONArray result = new JSONArray(); for (BigInteger value : values) result.put(value.toString(16)); return result; }
    private static JSONObject encode(JPAKERound1Payload p) throws Exception { return new JSONObject().put("id", p.getParticipantId()).put("gx1", p.getGx1().toString(16)).put("gx2", p.getGx2().toString(16)).put("kp1", proof(p.getKnowledgeProofForX1())).put("kp2", proof(p.getKnowledgeProofForX2())); }
    private static JSONObject encode(JPAKERound2Payload p) throws Exception { return new JSONObject().put("id", p.getParticipantId()).put("a", p.getA().toString(16)).put("kp", proof(p.getKnowledgeProofForX2s())); }
    private static JSONObject encode(JPAKERound3Payload p) throws Exception { return new JSONObject().put("id", p.getParticipantId()).put("mac", p.getMacTag().toString(16)); }
}
