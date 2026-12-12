# Multiplayer design

SoundStage multiplayer runs on [Mirror](https://github.com/MirrorNetworking/Mirror): on the local network with Mirror's KCP transport and LAN discovery, and over the internet through Unity Relay + Lobby. Code is in `Assets/Scripts/Net/`.

## The core idea: share the patch, not the sound

Every player runs its own audio engine. The network carries only patch state and a shared clock, so each machine hears the same music because it computes the same patch. No audio is streamed, and traffic is a few KB/s.

| Shared | How | Code |
|---|---|---|
| Which devices exist, where they are | create / move / delete messages; moves ~20/s unreliable plus a final reliable pose | `NetDevice` |
| Knobs, sliders, switches, buttons, keys, drum hits | a value or event message per control | `NetControls` |
| Cables | connect / disconnect | `NetCables` |
| Tapes in decks | device + deck + sample hash | `NetTapes` |
| Hand-held parts (drumsticks, maracas, mic, air horn) | pose in the holder's hand, sounds | `NetTools` |
| Anything else (piano-roll content, grid edges…) | a content hash per device once a second; a change shares the whole patch (at most every 3 s per device) | `NetSync`, `NetDevice` |
| Tempo, beat, measure count, LFO phases, sequencer / timeline positions, arpeggiator state | a clock message twice a second | `NetClock`, `NetBeatSync`, `PulseClock` |
| Players | head + two hands (bone rotations, or fingertips for the phone's camera hand), predicted | `NetPlayer`, `NetHand`, `NetPredict` |
| Same physical room | room pose + two spots, members | `NetRoom` |
| Samples a patch uses | by SHA-256, on request, chunked through the host | `NetSamples`, `SampleIndex`, `SampleCache` |
| Hardware MIDI on a PC | device lists, remote select, notes forwarded | `NetMidi` |

## Sessions

- **Host-client.** One machine hosts; all changes go player → host → everyone. The host never sends to its own local client.
- **Zero-setup on the LAN:** listen for hosts 2 s plus a random 0–3 s, join the first found, otherwise host and advertise. Two lone hosts merge (the higher server ID joins the other). Up to 8 players.
- **Internet:** private rooms with 6-character codes. The lobby is tagged with a PBKDF2 hash of the code, and the relay join code is stored encrypted with a key from the code, so the lobby list doesn't give rooms away. Whoever enters a code first hosts. 4 players; ends after 10 minutes idle or 3 hours. Anonymous Unity sign-in. A fork needs **its own Unity Cloud project** with Relay and Lobby turned on (`cloudProjectId` in ProjectSettings).
- **Joining** loads the host's whole patch (gzipped XML plus one network ID per device in list order). A joining machine sends nothing until that patch has arrived (`NetSync.Active`).
- **Host migration:** the host tells each player its place in line. When the host leaves, the next player takes over at once with its own patch and IDs; the others reconnect and keep their patch if it matches.
- **Network version:** a fingerprint of every message's fields goes in the LAN handshake and the lobby tag (`[NetSession] network version …` in the log). Builds with different messages don't see each other, so rebuild every platform together.

## Timing

- Joined machines compare their clock with the host's. More than 250 ms off, they jump; otherwise they run up to 3% fast or slow until in line (`masterControl.SlewClock`, on the audio thread, never backwards).
- Each machine allows for its own output latency (`AudioLatency`, AUDIO DELAY, mic calibration), so beats line up in the air, not just in the buffers.
- Sequencers and timelines send "position minus clock time played"; off by the same amount twice in a row, they're moved into line (the host wins). Sequencers driven by a pulse input keep their offset from the master clock in the patch, so a joining machine rebuilds them in place.
- Live playing (keys, drum hits) reaches others one network delay late (~20 ms on home Wi-Fi, ~150 ms between continents). Clocked devices stay in time.

## Same room

ALIGN ROOM: touch spot 1, then spot 2, a metre or more apart (controller tip + B, or fingertip + pinch; on the phone, aim and press MARK SPOT). The first player defines the room; later players' rigs are moved so their spots land on the room's (rejected if the spacing differs by more than 25 cm). In a room the thumbstick is off unless MOVE ROOM is on, which moves everyone's rig together. Re-centring the headset breaks alignment.

## Samples

Built-in samples are on every machine; user samples (recordings, imported files) exist on one. Tapes and patches carry the sample's SHA-256 next to its path. A machine missing a sample first restores it from its own bundled archive if it's a built-in, then asks the host, which fetches it from any player who has it. Received samples are untrusted: size limits, hash check, header sniffing, decoded by managed code and rewritten as a fresh PCM WAV, stored in a cache by hash, never executed. Limits: 50 MB per sample on the LAN, 5 MB over the internet (relay bandwidth). Saving a scene copies the received samples it uses into `Samples/Sessions/`.

## Avatars

Head = SoundStage's headset model tinted per player; hands = the tracked hand mesh driven by the sender's bone rotations, the controller model, or dots (palm + fingertips) where there's no hand model (PC without a runtime, or the phone's camera hand). Poses are carried forward to "now" along their smoothed velocity (`PosePredictor`: at most 100 ms, nothing after 350 ms without a pose). Avatars get an alpha-writing pass so passthrough doesn't show through them.

## Our changes to Mirror

`Assets/Mirror` is **Mirror 96.0.1** from the Asset Store, imported unchanged on 2026-11-14 (commit 341036d), with two fixes since. **Keep them when upgrading Mirror** until Mirror has its own fix. Both are in `Assets/Mirror/Components/Discovery/NetworkDiscoveryBase.cs` and marked with comments starting `SoundStage`; `git log -- Assets/Mirror` lists every commit that touched Mirror (c237c7e, 44a930d).

| Fix | Where | Why |
|---|---|---|
| Listen loops keep their own socket and stop when it's closed or replaced; errors wait 50 ms before retrying (c237c7e, 2026-11-28) | `ServerListenAsync`, `ClientListenAsync` | After `StopDiscovery()` the socket field became null while a receive was pending; the old loop then went round with a null socket, threw and swallowed the exception for ever, on the main thread. A headset that handed hosting over as it went to sleep woke up frozen (sound, no picture). Reported upstream: [Mirror #4134](https://github.com/MirrorNetworking/Mirror/issues/4134). |
| `BroadcastDiscoveryRequest` only stops a plain client, not a host (44a930d, 2026-11-30) | `BroadcastDiscoveryRequest` | A host is also connected as a client (its own player), so the stock check stopped a host's search before it sent anything, and two lone hosts never found each other to merge. |

Not changes to Mirror, but next to it: the internet transport (`Scripts/Net/UtpRelayTransport.cs`, Mirror over Unity Transport + Relay) and the LAN discovery that reports player counts (`Scripts/Net/SoundStageDiscovery.cs`) are our own files, so an upgrade doesn't touch them, but check they still compile against the new Mirror.

The fixes are also kept as a patch outside the Mirror folder, so an upgrade can't delete it: `docs/patches/mirror-96.0.1-soundstage.patch` (`git apply --check` it first, then `git apply`).

To upgrade: import the new Mirror, re-apply the two fixes with the patch or by hand (or check the new version fixes them: the frozen-wake test is a host whose headset sleeps while another player is joined), rebuild every platform together (the network version may change), and test hosting, joining, host migration and two lone hosts merging.

## Testing tips

- Check that the `network version` line matches on every machine.
- Log tags: `[NetSession]`, `[NetSync]`, `[NetClock]` (offset every 10 s), `[NetRoom]`, `[NetTools]`, `[NetTapes]`, `[NetSamples]`, `[NetMidi]`, `[NetInternet]`, `[Utp]` (relay traffic per minute), `[NetTraffic]`.
- The relay drops a player that's silent for ~10 s; a sleeping headset drops out.
- The TEST HARNESS plays with itself in a session too, which shakes out sync bugs.
