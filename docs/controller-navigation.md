# Controller-first UI navigation

The interface is designed for DualShock 4 navigation. The input backend should translate SDL or Orbis button events into the platform-neutral `Ds4Control` enum; UI code must not rely directly on raw button indexes.

| Control | Default action |
|---|---|
| D-pad | Navigate |
| Cross | Confirm |
| Circle | Back |
| Square | Stop generation |
| Triangle | New conversation |
| Options | Settings |
| L1 / R1 | Previous / next scroll page |

The on-screen keyboard is the fallback for text entry. The UI must keep controller navigation active while the local model is loading or generating. Touchscreen controls are not part of the gameplay/chat input layout.
