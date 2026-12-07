#!/usr/bin/env python3
"""Independent science reference for School of Discovery (stdlib only).

This is NOT the production game engine. Run: python reference/reference_pendulum.py
It numerically integrates nonlinear pendulum motion and checks invariants,
then runs a blind-style bounded hypothesis comparison from noisy measurements.
"""
from __future__ import annotations
import json
import math
import random
from dataclasses import dataclass
from pathlib import Path


@dataclass(frozen=True)
class PendulumConfig:
    length_m: float
    gravity_m_s2: float = 9.80665
    amplitude_deg: float = 5.0
    damping_s_1: float = 0.0


def derivatives(theta: float, omega: float, g: float, length: float, damping: float) -> tuple[float, float]:
    return omega, -(g / length) * math.sin(theta) - damping * omega


def rk4(theta: float, omega: float, step: float, g: float, length: float, damping: float):
    k1t, k1w = derivatives(theta, omega, g, length, damping)
    k2t, k2w = derivatives(theta + .5 * step * k1t, omega + .5 * step * k1w, g, length, damping)
    k3t, k3w = derivatives(theta + .5 * step * k2t, omega + .5 * step * k2w, g, length, damping)
    k4t, k4w = derivatives(theta + step * k3t, omega + step * k3w, g, length, damping)
    return (theta + step * (k1t + 2*k2t + 2*k3t + k4t)/6,
            omega + step * (k1w + 2*k2w + 2*k3w + k4w)/6)


def period_numeric(cfg: PendulumConfig) -> float:
    if cfg.length_m <= 0 or cfg.gravity_m_s2 <= 0 or not 0 < cfg.amplitude_deg < 180 or cfg.damping_s_1 < 0:
        raise ValueError("invalid physical configuration")
    p0 = 2 * math.pi * math.sqrt(cfg.length_m / cfg.gravity_m_s2)
    step = min(0.0015, p0 / 900)
    theta = math.radians(cfg.amplitude_deg)
    omega = 0.0
    elapsed = 0.0
    crossings = []
    for _ in range(int(4.5 * p0 / step) + 5):
        old_theta = theta
        theta, omega = rk4(theta, omega, step, cfg.gravity_m_s2, cfg.length_m, cfg.damping_s_1)
        if old_theta > 0 >= theta and omega < 0:
            frac = old_theta / (old_theta - theta)
            crossings.append(elapsed + step * frac)
            if len(crossings) == 2:
                return crossings[1] - crossings[0]
        elapsed += step
    raise RuntimeError("did not find two crossings (damping/solver domain)")


def estimate_exponent(data: list[tuple[float, float]]) -> tuple[float, float]:
    """Unrestricted log-log exponent estimate, not supplied the true exponent."""
    xs = [math.log(length) for length, period in data]
    ys = [math.log(period) for length, period in data]
    xm, ym = sum(xs) / len(xs), sum(ys) / len(ys)
    den = sum((x - xm)**2 for x in xs)
    if den == 0:
        raise ValueError("need multiple length settings")
    p = sum((x - xm)*(y - ym) for x, y in zip(xs, ys)) / den
    a = math.exp(ym - p * xm)
    return p, a


def compare_hypotheses(data: list[tuple[float, float]], candidates: tuple[float, ...] = (-1.0, -0.5, 0.0, .5, 1.0, 2.0)):
    """Least squares in measured period; chooses a model from a predefined grammar."""
    result = []
    for p in candidates:
        basis = [x**p for x, _ in data]
        a = sum(v*y for v, (_, y) in zip(basis, data)) / sum(v*v for v in basis)
        mse = sum((y - a*v)**2 for v, (_, y) in zip(basis, data)) / len(data)
        result.append({"exponent": p, "scale": a, "mse": mse})
    return sorted(result, key=lambda d: d['mse'])


def noisy_measurements(gravity: float, seed: int, lengths: list[float], sigma: float = .002, rep: int = 4):
    rng = random.Random(seed)
    rows = []
    for length in lengths:
        period = period_numeric(PendulumConfig(length, gravity))
        for _ in range(rep):
            rows.append((length, period + rng.gauss(0.0, sigma)))
    return rows


def assert_close(a: float, b: float, rel: float, description: str):
    if not math.isclose(a, b, rel_tol=rel):
        raise AssertionError(f"{description}: {a} != {b}; relative tolerance {rel}")


def run_tests():
    small = period_numeric(PendulumConfig(1, 9.80665, 3))
    small_formula = 2 * math.pi * math.sqrt(1 / 9.80665)
    assert_close(small, small_formula, .002, "small-angle approximation")
    x4 = period_numeric(PendulumConfig(4, 9.80665, 3))
    assert_close(x4 / small, 2, .002, "T proportional to sqrt L")
    lower_g = period_numeric(PendulumConfig(1, 9.80665/4, 3))
    assert_close(lower_g / small, 2, .002, "T proportional to 1/sqrt g")
    large = period_numeric(PendulumConfig(1, 9.80665, 60))
    assert large > small * 1.07, "finite amplitude correction missing"
    assert period_numeric(PendulumConfig(1, 9.80665, 60)) == large, "solver nondeterminism"
    try:
        period_numeric(PendulumConfig(0))
    except ValueError:
        pass
    else:
        raise AssertionError("invalid L not rejected")
    print("SCIENCE TESTS: PASS (6 checks)")
    return small, large


def make_report():
    small, large = run_tests()
    lengths = [0.22, 0.38, 0.65, 1.1, 1.6, 2.45]
    train = noisy_measurements(7.4, 101, lengths)
    # Prospective measurements: DO NOT include these in model selection.
    holdout_lengths = [0.29, 1.34, 2.1]
    fitted_p, fitted_a = estimate_exponent(train)
    ranked = compare_hypotheses(train)
    prediction = [(l, ranked[0]['scale'] * l**ranked[0]['exponent']) for l in holdout_lengths]
    holdout = noisy_measurements(7.4, 202, holdout_lengths, rep=1)
    holdout_mae = sum(abs(pred - obs[1]) for (_, pred), obs in zip(prediction, holdout)) / len(holdout)
    assert abs(fitted_p - .5) < .015, f"Exponent inferred badly: {fitted_p}"
    assert ranked[0]['exponent'] == .5, "Should favor sqrt L for this noisiness"
    assert holdout_mae < .015, "Prospective test error too large"
    print(f"Pendulum T(3°)={small:.6f} s; T(60°)={large:.6f} s; increase={(large/small-1)*100:.2f}%")
    print(f"Hidden gravity changed to 7.4; inferred exponent p={fitted_p:.4f}; winner p={ranked[0]['exponent']:.2f}; holdout MAE={holdout_mae:.5f}s")
    print("RESEARCH AGENT REFERENCE: PASS")
    return {
        "schema_version": "1.0.0",
        "model": "simple_nonlinear_pendulum",
        "scope": "reference model, not game production code",
        "hidden_gravity_for_test_only": 7.4,
        "seed_train": 101,
        "seed_prospective": 202,
        "train": [{"length_m": x, "period_s": y} for x, y in train],
        "candidate_scores": ranked,
        "inferred_exponent": fitted_p,
        "prospective_prediction": [{"length_m": x, "period_predicted_s": y} for x, y in prediction],
        "prospective_observations": [{"length_m": x, "period_s": y} for x, y in holdout],
        "holdout_mae_s": holdout_mae,
        "notes": "Do not expose hidden_gravity_for_test_only to game researcher. This report is for developer acceptance."
    }


if __name__ == '__main__':
    report = make_report()
    output = Path(__file__).with_name("reference_run_output.json")
    output.write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print("WROTE", output)
