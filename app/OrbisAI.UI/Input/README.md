# Input adapter

Convert platform input into logical actions before it reaches page components. Do not embed raw Orbis/SDL button indexes in individual screens.

The adapter owns DualShock 4 mapping, focus traversal, repeat behavior, back/confirm dispatch and the PS4 on-screen keyboard handoff. It must avoid focus on hidden/disabled controls and must return focus to the control that launched a modal when the modal closes.

Text editing uses the supported PS4 text-entry path. Touch controls are not required.
