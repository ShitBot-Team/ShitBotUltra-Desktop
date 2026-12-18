package main

import (
	"bytes"
	"encoding/json"
	"errors"
	"os"
	"path/filepath"
	"strings"
	"testing"

	core "github.com/ShitBot-Team/ShitBotUltra/runtime"
)

func TestHelpAndVersion(t *testing.T) {
	var out bytes.Buffer
	if err := run([]string{"--version"}, strings.NewReader(""), &out); err != nil {
		t.Fatalf("--version failed: %v", err)
	}
	if !strings.Contains(out.String(), core.ComponentID) {
		t.Fatalf("expected component id in version output, got %q", out.String())
	}

	out.Reset()
	if err := run([]string{"--help"}, strings.NewReader(""), &out); err != nil {
		t.Fatalf("--help failed: %v", err)
	}
	if !strings.Contains(out.String(), "config validate") {
		t.Fatalf("expected config validate usage in help, got %q", out.String())
	}
}

func TestConfigValidateReadOnly(t *testing.T) {
	dir := t.TempDir()
	validYAML := `config_version: 1
webui: true
http:
  listen: 127.0.0.1:17880
  admin_token: file:admin.token
`
	cfgFile := filepath.Join(dir, "config.yaml")
	if err := os.WriteFile(cfgFile, []byte(validYAML), 0o600); err != nil {
		t.Fatal(err)
	}

	var out bytes.Buffer
	if err := run([]string{"config", "validate", "--config-dir", dir}, strings.NewReader(""), &out); err != nil {
		t.Fatalf("expected valid config to succeed, got %v (out=%s)", err, out.String())
	}
	var res core.Validation
	if err := json.Unmarshal(out.Bytes(), &res); err != nil || !res.Valid {
		t.Fatalf("unexpected validation json: %s (err=%v)", out.String(), err)
	}
	if _, err := os.Stat(filepath.Join(dir, "run")); !os.IsNotExist(err) {
		t.Fatal("config validate must not create lock or run directory")
	}

	out.Reset()
	err := run([]string{"config", "validate", "--file", "-"}, strings.NewReader("config_version: 999\n"), &out)
	if !errors.Is(err, errInvalidConfig) {
		t.Fatalf("expected errInvalidConfig on invalid stdin yaml, got %v", err)
	}

	if err := runServe([]string{"--webui", "--no-webui"}); err == nil {
		t.Fatal("expected conflicting --webui and --no-webui flags to fail")
	}
	if err := runServe([]string{"--debug", "--webui", "--no-webui"}); err == nil {
		t.Fatal("expected --debug flag to parse cleanly alongside conflicting WebUI flags")
	}
	out.Reset()
	if err := run([]string{"--help"}, strings.NewReader(""), &out); err != nil {
		t.Fatalf("--help failed: %v", err)
	}
	if !strings.Contains(out.String(), "--debug") || !strings.Contains(out.String(), "--port") {
		t.Fatalf("expected --debug and --port flags in help output, got %q", out.String())
	}
	if err := runServe([]string{"--port", "70000"}); err == nil {
		t.Fatal("expected out-of-range --port to fail")
	}
	if err := runServe([]string{"--port", "18080", "--webui", "--no-webui"}); err == nil {
		t.Fatal("expected --port flag to parse cleanly alongside conflicting WebUI flags")
	}
}
