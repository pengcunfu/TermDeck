# ============================================================
#  TermDeck - build / release entry point
#  Run `make` (or `make help`) for the target list.
#
#  KEEP THIS FILE PURE ASCII. GNU Make on Windows transcodes
#  non-ASCII text read from the makefile, so UTF-8 comments and
#  strings come out as mojibake in `make help`.
#  Check: LC_ALL=C grep -c '[^ -~	]' Makefile    # must be 0
# ============================================================

# --- Windows shell bootstrap (do not remove) -----------------------------
ifeq ($(OS),Windows_NT)
  sp       := $(subst ,, )
  GIT_ROOT := $(patsubst %/cmd,%,$(firstword $(filter %/cmd,$(subst ;, ,$(subst \,/,$(PATH))))))
  ifeq ($(wildcard $(GIT_ROOT)/usr/bin/sh.exe),)
    GIT_ROOT := $(firstword $(foreach d,C:/Program$(sp)Files/Git C:/Program$(sp)Files$(sp)(x86)/Git,\
                  $(if $(wildcard $(d)/usr/bin/sh.exe),$(d))))
  endif
  ifneq ($(GIT_ROOT),)
    PATH_SEP := $(if $(findstring ;,$(PATH)),;,:)
    SHELL    := $(GIT_ROOT)/usr/bin/sh.exe
    export PATH := $(GIT_ROOT)/usr/bin$(PATH_SEP)$(PATH)
  endif
endif

# ============================================================
#  CONFIG
# ============================================================
APP_ID      := TermDeck
CSPROJ      := TermDeck/TermDeck.csproj
RUNTIME     := win-x64

PUBLISH_DIR := publish/$(RUNTIME)
RELEASE_DIR := publish/release

# Production install replaced by `make upgrade` (Windows only).
# Override on the command line, e.g.
#   make upgrade UPGRADE_EXE=D:/Other/TermDeck/TermDeck.exe
UPGRADE_EXE  ?= D:/App/Tools/TermDeck/TermDeck.exe
UPGRADE_FROM ?= $(PUBLISH_DIR)/TermDeck.exe

VER := $(strip $(file <VERSION))

PS ?= $(if $(wildcard C:/Program$(sp)Files/PowerShell/7/pwsh.exe),pwsh,powershell)

CONFIG ?= Release
ARGS   ?=
UPGRADE_ARGS ?=
BUMP_ARGS ?=

# ============================================================
.DEFAULT_GOAL := help

.PHONY: help build run test publish package upgrade bump-version verify clean stop-app webui

help:
	@echo "TermDeck - available commands"
	@echo "$(if $(VER),  current version: $(VER),[warn] VERSION file missing)"
	@echo ""
	@echo "  make webui        Build the Vue single-page shell (webui/dist)"
	@echo "  make build        Build webui then the solution ($(CONFIG))"
	@echo "  make run          Build and run the WPF host (Debug)"
	@echo "  make test         Run the xunit suite (TermDeck.Tests)"
	@echo "  make publish      Single-file publish -> $(PUBLISH_DIR)/"
	@echo "  make package      Portable zip + NSIS installer -> $(RELEASE_DIR)/"
	@echo "  make upgrade      Bump patch version, publish, then stop/replace/restart production exe"
	@echo "  make bump-version Bump version only (VERSION + csproj + CHANGELOG)"
	@echo "  make verify       Check VERSION / TermDeck.csproj / CHANGELOG agree"
	@echo "  make stop-app     Close a running host instance"
	@echo "  make clean        Remove build output"
	@echo ""
	@echo "  upgrade target: $(UPGRADE_EXE)"
	@echo "  make upgrade UPGRADE_ARGS=-DryRun    show what upgrade would do (version not bumped)"
	@echo "  make upgrade BUMP_ARGS=\"-Part minor\"   choose version bump (default: patch)"
	@echo "  make upgrade BUMP_ARGS=\"-Note \\\"...\\\"\"   custom changelog bullet"
	@echo "  CONFIG overrides the build configuration (default: Release)"

stop-app:
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/stop-app.ps1

webui:
	@cd webui && { [ -d node_modules ] || npm install --no-audit --no-fund; } && npm run build

build: webui stop-app
	@dotnet build TermDeck.slnx -c $(CONFIG) --nologo

run: webui stop-app
	@dotnet run --project $(CSPROJ) -c Debug

test:
	@dotnet test TermDeck.Tests/TermDeck.Tests.csproj -c $(CONFIG) --nologo

publish: webui
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/publish.ps1 $(ARGS)
	@echo "[ok] published -> $(PUBLISH_DIR)"

package: webui
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/package-release.ps1 -OutputDir $(RELEASE_DIR) $(ARGS)
	@echo "[ok] release -> $(RELEASE_DIR)"

# Bump VERSION / csproj / CHANGELOG only.
bump-version:
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/bump-version.ps1 $(BUMP_ARGS)

# Bump the patch version (unless UPGRADE_ARGS contains -DryRun), publish, then
# upgrade the production install in place:
# stop current instance -> backup to <exe>.bak -> replace -> start.
# Rolls back to the backup if the new exe fails to start.
upgrade:
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/bump-version.ps1 $(BUMP_ARGS) $(if $(findstring DryRun,$(UPGRADE_ARGS)),-DryRun,)
	@$(MAKE) publish ARGS="$(ARGS)"
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/upgrade.ps1 -From "$(UPGRADE_FROM)" -To "$(UPGRADE_EXE)" $(UPGRADE_ARGS)

verify:
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/verify-version.ps1 $(ARGS)

clean:
	@rm -rf TermDeck/bin TermDeck/obj TermDeck.Core/bin TermDeck.Core/obj \
		TermDeck.Tests/bin TermDeck.Tests/obj bin obj "$(PUBLISH_DIR)" \
		TermDeck-*.zip webui/dist
	@echo "[ok] cleaned build output"
