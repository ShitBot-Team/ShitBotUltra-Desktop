module github.com/ShitBot-Team/ShitBotUltra-Desktop/core-host

go 1.24.0

// Only Debug builds link a Core checkout through a temporary Go workspace.
// Release packaging downloads the already-built host from a verified Core
// release. This adapter contains no Core business implementation of its own.
require github.com/ShitBot-Team/ShitBotUltra v0.0.0
