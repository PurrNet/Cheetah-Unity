<!-- Written by the framework's docs tool from its shared page shared-play.md: edit that page and write it again, not this file. -->

# Trying simulation edits together

**Shared Play** lets one host change simulated code while everyone plays the same match.
Save a method body on the host and each paired coworker builds the edit locally. Undo and
save to go back. The coworker's project files stay unchanged.

Start on the same project revision, engine frontend and Purr version. Use a private match.
Give each coworker a separate invitation through a private channel. **Only follow someone
you trust to run code on your machine.** Pair again for each session.

## Pair before playing

In both editors open **Window → PurrNet Simulation → Shared Play**. The host chooses
**Host and copy invitation**, then **Invite another coworker** for any additional editors.
Each coworker pastes their invitation and chooses **Follow this host for one Play**.
Enter Play and host and join normally through PurrNet. Every connected client must pair
before the host can publish.

## What to change

Try changing a speed calculation or a command's effect. Keep the same state layout, scripts,
scene, packages and assets. View code stays local. For structural changes, sync the project
and start a new session. Use version control to keep an edit.

A compile error or a different simulation build on a coworker's machine stops the edit before
the switch. Check both editors and save again. If a connection drops during the switch, stop
and pair again. Shared Play is absent from exported games and development players.
