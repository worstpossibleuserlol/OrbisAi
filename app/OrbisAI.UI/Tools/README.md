# Built-in tools module

Tools are registered in a local app-owned catalog and invoked explicitly by the user or assistant coordinator. A tool declares its ID, display name, input limits, whether it requires an active model, cancellation support and output type.

Initial tools: calculator, summarizer, translator, writing assistant, code explanation and local custom prompt presets.

No tool may introduce a cloud API, external account, hidden network request, arbitrary command execution or dynamic native-library loading.
