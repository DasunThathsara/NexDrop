# Bouncy Castle libraries

These unmodified release binaries are used for password-authenticated four-digit PIN pairing (J-PAKE).

- .NET: BouncyCastle.Cryptography 2.7.0, `lib/net6.0`, from https://api.nuget.org/v3-flatcontainer/bouncycastle.cryptography/2.7.0/bouncycastle.cryptography.2.7.0.nupkg
- Java/Android: bcprov-jdk18on 1.83, from https://repo.maven.apache.org/maven2/org/bouncycastle/bcprov-jdk18on/1.83/bcprov-jdk18on-1.83.jar

See LICENSE-BouncyCastle.md. The Android build shrinks unused library classes with the Android SDK's R8 tool. The libraries implement J-PAKE; NexDrop supplies message framing, TLS certificate binding, PIN expiry and attempt limits.
