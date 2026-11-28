# Model setup and first-run behavior

1. Place the licensed GGUF model file at the manifest's `install_path`.
2. Verify the file exists and can be opened before enabling the New Chat action.
3. Show the model name, file size, and load state in a local Model Status screen.
4. If the file is missing or invalid, show a clear local error and keep the application usable; do not silently attempt a network download.
5. Keep the model path configurable inside the app's local settings.
6. Keep the initial context and output limits conservative until measurements on PS4 hardware are available.

The manifest describes a candidate. It does not claim the model has been packaged, loaded, or benchmarked on a PS4.
