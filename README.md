# Heureka — School of Discovery (Школа открытий)

> **An interactive scientific discovery environment where a human researcher and an AI "Blind Scientist" uncover physical laws across 5 historical eras (1600–1905) without textbook spoilers.**

---

## 1. Product Purpose

**Heureka (School of Discovery `v1.0.0`)** is a desktop scientific discovery environment where learners and AI agents investigate physical phenomena through noisy instrument measurements, pre-registered hypotheses, and historical constraints rather than looking up answers.

---

## 2. Problem Statement

In conventional educational simulations, LLMs act as textbook oracles—reciting laws from pretraining memory rather than modeling genuine scientific inquiry.

Heureka places both the user and an AI researcher (`BlindScientistAgent`) behind an **epistemic and historical firewall**: the physics engine computes hidden ground-truth states, instruments return measurements with realistic noise and calibration limits, and hypotheses must be SHA-256 pre-registered before running experiments.

---

## 3. Concept & Architecture

```mermaid
flowchart TB
    UI["Discovery.Desktop (WPF, 11-Screen Workshop) & Discovery.Godot (4.7.2 Bridge)"]
    Hist["Discovery.History (HistoryFirewall: 5 Eras 1600-1905)"]
    Phys["Discovery.Physics (RK4 + Hermite ODEs, 24 Experiments E01-E24)"]
    Inst["Discovery.Instruments (Realistic Noise, Calibration, Error Bars)"]
    Agent["Discovery.Agents (BlindScientistAgent + ScientificDebateCoordinator + Optional LLM Adapter)"]
    DB["SQLite WAL Storage (Microsoft.Data.Sqlite)"]

    UI --> Hist
    UI --> Phys
    Phys --> Inst
    Inst --> UI
    Inst --> Agent
    Hist --> Agent
    UI --> DB
```

### Epistemic Separation: Working Simulations vs. Experimental Agents vs. Research Hypotheses

1. **Working Simulations (`Discovery.Physics`, `Discovery.Instruments`, `Discovery.History`):**
   - Deterministic RK4 + Hermite ODE and algebraic simulation engine across 24 experiments (`E01–E24`: mechanics, optics, thermodynamics, electromagnetism, early quantum/relativity).
   - Procedurally generated 2.5D/3D visuals (`LaboratoryViewportControl`), plots (`ScientificPlotControl`), and PCM WAV audio (`ProceduralSoundEngine`) with zero third-party copyrighted media.
2. **Experimental Agentic Mechanisms (`Discovery.Agents`):**
   - Offline `BlindScientistAgent` (Bayesian Information Criterion model selection + SHA-256 pre-registered predictions), `ScientificDebateCoordinator`, `AgentBenchmarkRunner`, and optional `LlmResearcherAdapter`.
   - Verified on controlled benchmarks (e.g., `B01` pendulum scaling) rather than open-ended live classroom deployments.
3. **Research Hypotheses (Unverified / Future Study):**
   - Longitudinal pedagogical effectiveness for human students, live multi-agent debates using paid external LLMs, and cross-curriculum transfer remain open research hypotheses not yet evaluated in field trials.

For full specifications, see [00_PRODUCT_SPEC.md](00_PRODUCT_SPEC.md)–[11_RISKS_AND_KPIS.md](11_RISKS_AND_KPIS.md), [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md), and [SBOM.json](SBOM.json).

---

## 4. Key Features

- **24 Interactive Experiments (`E01–E24`):** Pendulum, optics, thermodynamics, electromagnetism, and early quantum/relativity phenomena.
- **11-Screen Desktop Workshop:** Experiment bench, error-bar plots, hypothesis ledger, historical timeline, and debate view.
- **Offline-First AI Scientist:** Runs full experimental discovery loops and benchmarks without requiring any external API key.
- **Independent Reference Validator:** Python reference pendulum model (`reference/reference_pendulum.py`) and JSON schema validator (`reference/validate_package.py`).

---

## 5. Screenshots

### Welcome & Era Selection
![Heureka Screen 00](docs/screenshots/heureka_screen_00.png)

### Experiment Workshop (E01 Pendulum)
![Heureka E01 Workshop](docs/screenshots/heureka_E01_workshop.png)

### Scientific Analysis & Hypothesis View
![Heureka Screen 02](docs/screenshots/heureka_screen_02.png)

---

## 6. Installation & Minimal Reproducible Run

### Prerequisites
- .NET 10 SDK (Windows x64)
- Python 3.10+ (`jsonschema` for package validation)

### Build, Test & Launch
```powershell
dotnet test Discovery.sln
python reference/validate_package.py
dotnet run --project src/Discovery.Desktop
```

---

## 7. Test Results & Verification

- **Automated xUnit Tests (`Discovery.Tests`):** `42/42` tests passing.
- **Numerical Accuracy:** Pendulum simulation verified within `0.0171%` against the independent Python reference model.
- **Agent Benchmark (`B01`, 20 random seeds):** `100%` recovery of $\sqrt{L}$ scaling, `0%` false discoveries, and `11.2x` lower MAE than random baseline (`ACCEPTANCE_REPORT.md`, `VALIDATION_REPORT.txt`).

---

## 8. Limitations & Readiness Stage

- **Readiness Stage:** `v1.0.0` completed prototype release (active development paused).
- **Limitations:**
  - Live external paid LLM debates and longitudinal classroom A/B studies have not been conducted.
  - Primary UI and specifications (`00..11_*.md`) are in Russian.
  - Windows installer (`DiscoverySetup.exe`) is an unsigned developer build.

---

## 9. Author Role & AI-Agent Attribution

- **Author (Ruslan Nazarov — AI Product Architect & Researcher):** Conceived the "Blind Scientist" and `HistoryFirewall` methodology, authored the complete specification suite (`00_PRODUCT_SPEC.md`–`11_RISKS_AND_KPIS.md`), and led `v1.0.0` QA acceptance.
- **AI Coding Agents:** C#/.NET 10 implementation, RK4 physics modules, procedural rendering/audio, and xUnit test suite were implemented by AI coding agents under author specifications.

---

## License & Third-Party Notices

**All Rights Reserved** — Copyright (c) 2026 Ruslan Nazarov ([LICENSE](LICENSE)).

This proprietary notice does not apply to third-party libraries, runtimes, or components, which remain governed by their own respective licenses as documented in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and [SBOM.json](SBOM.json).
