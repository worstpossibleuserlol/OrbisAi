# Validation strategy

## Automated host checks

The GitHub Actions workflow:

1. Checks out the repository with the pinned llama.cpp submodule.
2. Verifies that the checked-out submodule matches the recorded gitlink.
3. Validates the local model manifest without downloading model weights.
4. Compiles and runs the portable conversation codec tests.
5. Compiles and runs the controller state tests.
6. Configures the OrbisAI CMake wrapper and builds the upstream llama.cpp library on an Ubuntu host.

A successful host build proves only that the pinned source and OrbisAI's CMake integration build on the GitHub Linux runner. It does not prove the same source builds with OpenOrbis or runs on a PS4.

## Local PS4 toolchain check

After installing the OpenOrbis PS4 toolchain, set `OO_PS4_TOOLCHAIN` to its installation directory and run:

```sh
sh scripts/check-openorbis-env.sh
```

The next validation step is to configure and build the Orbis target, then install the resulting PKG on a physical PS4 and record logs. No PS4 build or device benchmark is currently claimed.
