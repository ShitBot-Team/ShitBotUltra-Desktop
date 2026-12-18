// Debug builds produce this small executable as sbu.exe from the selected Core
// checkout. Release builds download the already-built Core host instead.
package main

import (
	"context"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"io"
	"log/slog"
	"os"
	"os/signal"
	"path/filepath"
	"strconv"

	core "github.com/ShitBot-Team/ShitBotUltra/runtime"
)

// Supplied by the release script from the checked-out Core revision.
var version = "local"

const maxValidateBytes = 4 << 20

var errInvalidConfig = errors.New("configuration validation failed")

func main() {
	if err := run(os.Args[1:], os.Stdin, os.Stdout); err != nil {
		if errors.Is(err, errInvalidConfig) {
			os.Exit(2)
		}
		fmt.Fprintln(os.Stderr, "Core host:", err)
		os.Exit(1)
	}
}

func run(args []string, stdin io.Reader, stdout io.Writer) error {
	if len(args) > 0 {
		switch args[0] {
		case "-h", "--help", "help":
			printHelp(stdout)
			return nil
		case "-v", "--version", "version":
			_, _ = fmt.Fprintf(stdout, "%s %s\n", core.ComponentID, version)
			return nil
		case "config":
			return runConfig(args[1:], stdin, stdout)
		case "serve":
			return runServe(args[1:])
		}
	}
	return runServe(args)
}

func printHelp(w io.Writer) {
	_, _ = fmt.Fprintf(w, "%s %s\n\nUsage:\n  sbu.exe [serve] [--config-dir <directory>] [--port <port>] [--webui | --no-webui] [--debug]\n  sbu.exe config validate [--config-dir <directory> | --file <path|->]\n  sbu.exe --version\n  sbu.exe --help\n", core.ComponentID, version)
}

func runServe(args []string) error {
	flags := flag.NewFlagSet("serve", flag.ContinueOnError)
	useWebUI := flags.Bool("webui", false, "enable WebUI for this Core session")
	noWebUI := flags.Bool("no-webui", false, "disable WebUI for this Core session")
	debug := flags.Bool("debug", false, "enable verbose debug logs (without exposing secrets)")
	configDir := flags.String("config-dir", defaultConfigDirectory(), "Core configuration directory")
	port := flags.Int("port", defaultPort(), "override HTTP/WebSocket listen port (1-65535)")
	if err := flags.Parse(args); err != nil {
		return err
	}
	if flags.NArg() != 0 {
		return fmt.Errorf("unexpected argument %q", flags.Arg(0))
	}
	if *useWebUI && *noWebUI {
		return errors.New("--webui and --no-webui cannot be specified together")
	}
	if *port < 0 || *port > 65535 {
		return errors.New("--port must be between 1 and 65535")
	}

	options := core.Options{
		ConfigDir:    *configDir,
		Version:      version,
		Port:         *port,
		DesktopToken: os.Getenv("SHITBOTULTRA_DESKTOP_TOKEN"),
	}
	if *debug {
		options.Logger = slog.New(slog.NewTextHandler(os.Stderr, &slog.HandlerOptions{Level: slog.LevelDebug}))
	}
	if *useWebUI {
		enabled := true
		options.WebUI = &enabled
	} else if *noWebUI {
		enabled := false
		options.WebUI = &enabled
	}
	instance, err := core.New(options)
	if err != nil {
		return err
	}
	ctx, cancel := signal.NotifyContext(context.Background(), os.Interrupt)
	defer cancel()
	// Run releases the Core lock and closes its services when the context is
	// cancelled. Desktop sends Ctrl+C when it owns and stops this process.
	return instance.Run(ctx)
}

func runConfig(args []string, stdin io.Reader, stdout io.Writer) error {
	if len(args) == 0 || args[0] != "validate" {
		return errors.New("usage: sbu.exe config validate [--config-dir <directory> | --file <path|->]")
	}
	flags := flag.NewFlagSet("config validate", flag.ContinueOnError)
	configDir := flags.String("config-dir", defaultConfigDirectory(), "Core configuration directory")
	filePath := flags.String("file", "", "YAML file path or '-' for stdin")
	if err := flags.Parse(args[1:]); err != nil {
		return err
	}
	if flags.NArg() != 0 {
		return fmt.Errorf("unexpected argument %q", flags.Arg(0))
	}

	var data []byte
	var err error
	if *filePath == "-" {
		data, err = io.ReadAll(io.LimitReader(stdin, maxValidateBytes+1))
		if err == nil && len(data) > maxValidateBytes {
			return errors.New("configuration input exceeds size limit")
		}
	} else {
		target := *filePath
		if target == "" {
			target = filepath.Join(*configDir, "config.yaml")
		}
		data, err = os.ReadFile(target)
	}
	if err != nil {
		return err
	}

	validation := core.ValidateConfig(data)
	encoded, err := json.Marshal(validation)
	if err != nil {
		return err
	}
	_, _ = fmt.Fprintln(stdout, string(encoded))
	if !validation.Valid {
		return errInvalidConfig
	}
	return nil
}

func defaultPort() int {
	if raw := os.Getenv("SHITBOTULTRA_PORT"); raw != "" {
		if port, err := strconv.Atoi(raw); err == nil && port > 0 && port <= 65535 {
			return port
		}
	}
	return 0
}

func defaultConfigDirectory() string {
	if directory := os.Getenv("SHITBOTULTRA_CONFIG_DIR"); directory != "" {
		return directory
	}
	executable, err := os.Executable()
	if err != nil {
		return ""
	}
	return filepath.Dir(executable)
}
