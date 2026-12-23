# Verification and driving checklist

The current development build has captured real **Assetto Corsa EVO 0.10.2** practice sessions. Local read-only checks found continuous raw frame sequences, matching raw and Parquet digests, readable inputs and lap timing, and a reconstructed GP route. This is evidence of acquisition and persistence. HUD agreement, exact track-limit timing, a qualifying live GT3 challenge and an actual broadcast still need separate checks.

## What has been exercised

| Area | Evidence | Remaining check |
| --- | --- | --- |
| EVO 0.10.2 practice | Real recordings read back locally. The decoder observed both valid and invalid flags. A non-GT3 session stayed outside the challenge. | Compare HUD gear, RPM, speed, steering, aids and timing at matching instants. Verify lap boundaries in a qualifying GT3. |
| Capture and storage | Synthetic Windows mappings, sampling ceiling, corrupt or missing chunks, WAL recovery, CSV and Parquet export, Replay isolation and restart checks. | Run another drive after a game update. Watch for stale or unsupported fields. |
| Challenge | Synthetic GP and GT3 qualification, disqualification reasons, faster invalid laps, separate best times, rule persistence and automatic disarming on restart. | Perform the isolated rehearsal below with an actual GT3. |
| Windows launcher | WPF build and default-only preview. PowerShell 5.1 and 7 run a disposable Demo host from paths containing spaces. Tests reject mismatched ports, instances, stale start times and executables. Damaged configuration and backup recovery are covered. | Interact with the native controls on the intended monitor and scaling setting. |
| Browser | Playwright checks the driver display at 1366×768, 1920×1080 and 2560×1440, editors, history, transparent viewer and reconnection. A synthetic browser stream verifies live challenge updates. | Check the exact browser-source settings used by the streaming computer. |
| LAN viewer | Automated address, endpoint, payload and isolation checks. | Check access from the configured second computer and confirm that management routes are unavailable there. |
| SimHub | Synthetic named pipe, field validation, source matching and isolated plugin compilation against local references. | Load the plugin in a real SimHub installation and compare data. |
| AC and DiRT | Synthetic AC page and DiRT UDP decoding. | Drive each target game and verify its version, units and connection lifecycle. |

No personal session files or driver results are included in this repository.

## 1. Verify ordinary practice

1. Start the service in **真实练习**. On `/challenge`, note the current official count and make sure the challenge is disarmed. Use **切回普通练习** between sessions if necessary.
2. In EVO, enter a solo Nürburgring GP practice. On `/debug`, check for the `ACEVO` source, advancing physics and graphics pages, the expected car, layout and version, and a healthy recording queue. The clock is capped at 60 Hz. Unique-frame frequency can be lower when pages repeat.
3. On `/dashboard`, compare gear, RPM, speed, throttle, brake and steering with the game. Pause and resume. Verify that the track position moves on the correct layout. A missing or out-of-range value may show `N/A`.
4. Complete an out-lap, a clean flying lap and a lap the game invalidates. In the history view, check that the pit lap is incomplete and the other verdicts match the HUD. A missing finish signal must leave the result pending.
5. Return to the menu and check that recording ends. Stop and restart Nagi, open the session in `/history`, inspect lap traces and choose **校验完整性**. The official count must still equal the starting count.

## 2. Rehearse the challenge away from real standings

Stop the existing service first. Use a fresh, ignored data directory. The commands below are for PowerShell in the repository root.

```powershell
$practiceCheck = Join-Path $PWD ('.local/gt3-check-' + [guid]::NewGuid().ToString('N'))
.\Start-NagiMotorsport.ps1 -Data $practiceCheck -AppWindow
```

1. Before entering a session, open `/challenge`, choose **创建正式挑战**, then **开启正式挑战模式**. **挑战待命** means that qualification is still pending.
2. Select direct EVO, a GT3 race car from the [exact model list](../src/Core/ChallengeRules.cs) and the Nürburgring GP circuit. Confirm **正式计圈中**. A road car, a one-make cup variant, the Nordschleife, an open route or an unknown track length must not qualify.
3. Complete one clean flying lap. After the finish is confirmed and stored, the official and complete counters should each rise by one without a browser refresh. Record the official best locally.
4. Complete one game-invalidated flying lap with a confirmed finish. Only the training total may rise. The official best and the green credit badge must stay unchanged. Pit, gap, AI, partial and unconfirmed laps do not count in either view.
5. Exit the session. Switch between **严格有效圈** and **训练完整圈**. Check the dashboard, overlay labels, filtered table and both best times. The official total at the top of `/challenge` must be identical in both views.
6. Restart using the **same rehearsal directory**. Check persistence and automatic disarming. Stop the rehearsal before returning to the normal data directory.

```powershell
.\Stop-NagiMotorsport.ps1
.\Start-NagiMotorsport.ps1 -Data $practiceCheck
# Inspect the rehearsal result, then return to normal practice.
.\Stop-NagiMotorsport.ps1
.\Start-NagiMotorsport.ps1
```

Rehearsal data is private even under `.local`. Keep it separate from the real database. Starting without `-Data` restores the usual environment or file setting.

## 3. Check the broadcast in preview

Use Demo data and a local preview scene. Add the `/overlay` browser source at the intended resolution. Check transparency over moving footage, legibility, selected counter label and reconnect behaviour. The viewer must omit the car identifier, machine statistics and driver controls. If LAN viewing is enabled, repeat from the configured viewer and confirm that `/api/live`, `/api/instance`, `/api/history` and `/ws/driver` remain unavailable. Going live is unnecessary.

## Interpretation limits

- EVO page layouts can change. Review decoder assumptions after upgrades, especially graphics validity offsets `3121` and `2849`. A game-invalid flag does not establish why the lap was invalid.
- Direct EVO sector splits remain unconfirmed. Matching SimHub data may supply them. Equal-distance sectors are never substituted.
- Rebuilding Parquet updates the derived telemetry columns. It preserves stored lap verdicts and challenge attribution. Old incomplete evidence cannot be upgraded into a clean lap by switching views.
- DiRT UDP `extradata=3` lacks track names and tyre pressures. Treat those fields as unavailable.

For public issues, describe the game build, field name, expected behaviour and a synthetic reproduction. Keep raw files, private settings, real addresses, logs and identifying screenshots off GitHub.
