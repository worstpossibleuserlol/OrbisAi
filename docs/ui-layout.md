# OrbisAI television interface

## Display target

- 16:9 landscape canvas, 1920 × 1080 target resolution.
- Full-screen application with a 48 px design safe margin.
- All primary controls stay inside the safe area; the target is designed for a television and viewed from a couch.
- The canvas size is a design target. The actual PS4 output mode, television overscan, and firmware rendering still require console verification.

## Visual direction

OrbisAI uses a restrained dark interface with a charcoal/navy canvas, subtly raised surfaces, readable high-contrast text, restrained cyan/blue accents, and consistent rounded corners. Layouts should feel spacious rather than card-heavy. Keep secondary information quiet and avoid repeating technical status labels across the main screen.

## Conversation screen

- Header: supplied OrbisAI logo and wordmark, with a compact model-selection shortcut.
- Sidebar: New chat, Conversations, Models, Settings, and About.
- Active profile: a small profile control at the bottom of the sidebar. It opens a menu for Profile, Settings, and Exit OrbisAI.
- Conversation area: the title, a short human-readable state, and a scrollable transcript.
- Composer: a wide, fixed bottom input surface with a clear Send/Stop action.
- Footer: concise DualShock 4 navigation hints.

The active-user lookup uses OrbisGL's UserService foreground/initial-user functions when available. The pinned OrbisGL API exposes the active user ID but does not expose a verified PS4 display-name or avatar lookup in this integration. Therefore the current UI uses a generic 'PS4 user' label when a console user session is detected and 'Local profile' as a fallback; it must not invent a PSN name or avatar.

## Secondary screens

- Conversations: browse, search, open, rename, and delete locally saved conversations.
- Models: inspect the supported local model path and load a GGUF file.
- Settings: change inference parameters saved in the OrbisAI save data when available.
- About: show project identity, framework attribution, and current validation limitations.
- Profile menu: open Settings or the exit confirmation without requiring an OrbisAI login.

## Controller and input

DualShock 4 is the primary input method. D-pad/left-stick navigation, Cross confirm, Circle back, Square stop, Triangle new chat, and Options settings are supported by the current input layer. The PS4 on-screen keyboard is used for text entry. Touchscreen-only interaction is not required.

## Verification boundary

A successful host build or package assembly does not prove that the UI fits every television, the active-user service is available on a target firmware, or that PS4 controller/keyboard behavior works on-console. Verify the final safe area, focus order, text legibility, profile fallback, storage, and local inference on the target console before release.
