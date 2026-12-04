# Acceptance matrix (RC175)

15 raids. X marks a value that misses the handoff document 1.2 target.

| raid | version | map | min | bots | PassThrough | zombie | Fika host | sources | attempt fail % | no-attempt /10m | teleports /4 bots /10m | stuck > 8 s | still % | rejoin p90 s | wait p90 s | brakes % | frame ms | met |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 20261120-211118-835-bigmap-g2 | V2-RC173r-SPT416 | bigmap | 6.5 | 4 | off | on | on | - | 0.0 | 9.19 X | 0.0 | 1 X | 3.4 X | 0.017 | 3.44 X | 0.96 | 0.275 | no |
| 20261120-223650-481-bigmap-g2 | V2-RC173s-SPT416 | bigmap | 4.2 | 4 | off | on | on | - | 0.0 | 2.41 X | 0.0 | 0 | 2.0 | 0.017 | 3.1 X | 1.32 | 0.298 | no |
| 20261121-103534-079-bigmap-g2 | V2-RC173u-SPT416 | bigmap | 13.6 | 4 | off | off | on | - | 0.0 | 0.0 | 2.95 X | 0 | 9.5 X | 0.0185 | 4.54 X | 0.0 | 0.18 | no |
| 20261121-115454-293-bigmap-g2 | V2-RC173v-SPT416 | bigmap | 9.9 | 4 | off | off | on | - | 2.27 X | 2.02 X | 1.01 X | 0 | 4.9 X | 0.02 | 5.57 X | 0.0 | 0.28 | no |
| 20261121-131021-480-bigmap-g2 | V2-RC173w-SPT416 | bigmap | 9.3 | 4 | off | off | on | - | 2.3 X | 1.08 X | 0.0 | 0 | 1.3 | 0.018 | 3.22 X | 0.0 | 0.259 | no |
| 20261121-141132-052-bigmap-g2 | V2-RC173x-SPT416 | bigmap | 10.1 | 4 | off | off | on | - | 1.05 | 0.0 | 0.0 | 1 X | 3.0 | 0.018 | 3.85 X | 1.06 | 0.255 | no |
| 20261121-163411-748-bigmap-g2 | V2-RC173y-SPT416 | bigmap | 7.3 | 4 | off | off | on | - | 0.0 | 1.37 X | 0.0 | 3 X | 7.2 X | 0.017 | 17.15 X | 1.0 | 0.297 | no |
| 20261121-174655-519-bigmap-g2 | V2-RC173z-SPT416 | bigmap | 5.9 | 4 | off | off | on | - | 0.0 | 0.0 | 0.0 | 0 | 3.4 X | 0.017 | 3.51 X | 1.12 | 0.305 | no |
| 20261121-201741-478-bigmap-g2 | V2-RC174-SPT416 | bigmap | 14.8 | 4 | off | on | on | Native, assault | 0.0 | 1.35 X | 0.0 | 0 | 1.7 | 0.016 | 3.43 X | 1.92 | 0.208 | no |
| 20261121-214519-497-bigmap-g2 | V2-RC174a-SPT416 | bigmap | 1.4 | 4 | off | off | on | - | 50.0 X | 0.0 | 0.0 | 0 | 3.5 X | n/a | 2.07 | 0.0 | 0.372 | no |
| 20261121-214917-525-bigmap-g5 | V2-RC174a-SPT416 | bigmap | 10.8 | 4 | off | on | on | Native, assault | 13.46 X | 0.0 | 0.0 | 0 | 0.9 | 0.017 | 0.87 | 0.0 | 0.183 | no |
| 20261121-224954-962-bigmap-g2 | V2-RC174b-SPT416 | bigmap | 3.9 | 4 | off | on | on | Native, assault | 0.0 | 0.0 | 0.0 | 0 | 0.9 | 0.018 | 0.93 | 4.35 | 0.261 | yes |
| 20261121-233414-978-bigmap-g2 | V2-RC174c-SPT416 | bigmap | 11.6 | 4 | off | on | on | Native, assault | 0.0 | 0.0 | 0.0 | 0 | 1.7 | 0.016 | 1.15 | 1.23 | 0.197 | yes |
| 20261122-093801-391-bigmap-g2 | V2-RC175-SPT416 | bigmap | 6.2 | 4 | off | on | on | - | 0.0 | 0.0 | 3.23 X | 0 | 1.4 | 0.0179 | 1.03 | 8.33 X | 0.205 | no |
| 20261122-094808-720-Interchange-g5 | V2-RC175-SPT416 | Interchange | 8.2 | 1 | on | on | on | Native, Orbit, assault | 0.0 | 1.21 X | 0.0 | 0 | 1.0 | 0.014 | 1.56 | 0.0 | 0.098 | no |

## Coverage

| dimension | value | raids | raids that met every target |
|---|---|---:|---:|
| map | bigmap | 14 | 2 |
| map | interchange | 1 | 0 |
| map | sandbox | 0 | 0 |
| followers | 1 | 1 | 0 |
| followers | 4 | 14 | 2 |
| PassThrough | on | 1 | 0 |
| zombie mode | on | 8 | 2 |
| PassThrough | off | 14 | 2 |
| zombie mode | off | 7 | 0 |
| Fika host | on | 15 | 2 |
| F4 regroup | player teleports > 0 | 15 | 2 |
| combat | fights > 0 | 4 | 0 |
| source | Native | 5 | 2 |
| source | Orbit | 1 | 0 |
| source | QuestingBotsSim | 0 | 0 |
| source | LootingBotsSim | 0 | 0 |
| source | BlackDiv | 0 | 0 |
| source | RUAF | 0 | 0 |
| source | UNTAR | 0 | 0 |

## Not met

- 20261120-211118-835-bigmap-g2: noAttemptPer10Min, stuckOver8s, stillWhilePlayerMovesPct, waitP90
- 20261120-223650-481-bigmap-g2: noAttemptPer10Min, waitP90
- 20261121-103534-079-bigmap-g2: teleportsPer4BotsPer10Min, stillWhilePlayerMovesPct, waitP90
- 20261121-115454-293-bigmap-g2: attemptFailurePct, noAttemptPer10Min, teleportsPer4BotsPer10Min, stillWhilePlayerMovesPct, waitP90
- 20261121-131021-480-bigmap-g2: attemptFailurePct, noAttemptPer10Min, waitP90
- 20261121-141132-052-bigmap-g2: stuckOver8s, waitP90
- 20261121-163411-748-bigmap-g2: noAttemptPer10Min, stuckOver8s, stillWhilePlayerMovesPct, waitP90
- 20261121-174655-519-bigmap-g2: stillWhilePlayerMovesPct, waitP90
- 20261121-201741-478-bigmap-g2: noAttemptPer10Min, waitP90
- 20261121-214519-497-bigmap-g2: attemptFailurePct, stillWhilePlayerMovesPct
- 20261121-214917-525-bigmap-g5: attemptFailurePct
- 20261122-093801-391-bigmap-g2: teleportsPer4BotsPer10Min, brakePct
- 20261122-094808-720-Interchange-g5: noAttemptPer10Min
- not covered by a raid that met every target: map interchange
- not covered by a raid that met every target: map sandbox
- not covered by a raid that met every target: followers 1
- not covered by a raid that met every target: PassThrough on
- not covered by a raid that met every target: zombie mode off
- not covered by a raid that met every target: combat fights > 0
- not covered by a raid that met every target: source Orbit
- not covered by a raid that met every target: source QuestingBotsSim
- not covered by a raid that met every target: source LootingBotsSim
- not covered by a raid that met every target: source BlackDiv
- not covered by a raid that met every target: source RUAF
- not covered by a raid that met every target: source UNTAR

## Checked by hand (not in the log)

- forward and reverse on the same links
- stop half-way and walk on
- combat interruption (fights in the log count)
- the routes: each source one route over 100 m through at least 2 links (the sweep and target events show the links crossed)
