
import numpy as np
import matplotlib.pyplot as plt

from model import Model


# Experiment settings
N_STEPS = 150
M = 50
N = 50
X = 10

AGENT_COUNTS = [20, 40, 60, 80, 100]
DIRTY_PROBS = [0.05, 0.10, 0.15, 0.20, 0.25]


def run_experiments():
    """Run all configurations 10 times and collect results."""

    shape = (len(DIRTY_PROBS), len(AGENT_COUNTS), X)
    moves = np.zeros(shape)
    cleaned = np.zeros(shape)

    # Test every combination of agents and dirt probability
    for i, p in enumerate(DIRTY_PROBS):
        for j, n in enumerate(AGENT_COUNTS):
            for z in range(X):
                model = Model(n_agents=n, d_p=p)
                model.run_for(N_STEPS)

                moves[i, j, z], cleaned[i, j, z] = model.final_stats()

    return moves, cleaned


def print_summary(moves, cleaned):
    """Print average movements and cleaning coverage."""

    for i, p in enumerate(DIRTY_PROBS):
        for j, n in enumerate(AGENT_COUNTS):
            print(f"AGENTS: {n} | DIRTY PROB : {p:.2f} | "
                  f"AVG_MOVES: {moves[i, j].mean():.3f} | "
                  f"AVG_CLEANED: {cleaned[i, j].mean():.3f}")


def save_csv(moves, cleaned, path="results.csv"):
    """Save individual simulation results to a CSV file."""

    rows = []

    for i, p in enumerate(DIRTY_PROBS):
        for j, n in enumerate(AGENT_COUNTS):
            for z in range(X):
                rows.append((n, p, z, moves[i, j, z], cleaned[i, j, z]))

    np.savetxt(
        path, rows, delimiter=",",
        fmt=["%d", "%.2f", "%d", "%.1f", "%.5f"],
        header="agents,dirty_prob,run,moves,cleaned",
        comments=""
    )


def plot_results(moves, cleaned):
    """Generate coverage, heatmap, and efficiency plots."""

    colors = plt.cm.viridis(np.linspace(0.1, 0.85, len(DIRTY_PROBS)))

    # Calculate cleaning efficiency
    efficiency = cleaned / moves * 1000
    subtitle = f"{M}x{N} grid, {N_STEPS} steps, {X} runs per setting"

    # Plot 1: Cleaning coverage vs number of agents
    fig1, ax = plt.subplots(figsize=(7, 5))

    for i, p in enumerate(DIRTY_PROBS):
        ax.errorbar(
            AGENT_COUNTS,
            cleaned[i].mean(axis=1),
            yerr=cleaned[i].std(axis=1),
            marker="o", capsize=3,
            color=colors[i], label=f"{p:.2f}"
        )

    ax.set(
        xlabel="Number of agents",
        ylabel="Fraction of dirty cells cleaned",
        title=f"Cleaning coverage (mean ± std)\n{subtitle}",
        xticks=AGENT_COUNTS
    )
    ax.legend(title="Dirty prob.")
    ax.grid(alpha=0.3)
    fig1.tight_layout()
    fig1.savefig("coverage.png", dpi=150)

    # Plot 2: Heatmap of average cleaning coverage
    fig2, ax = plt.subplots(figsize=(7, 5))

    mean_cleaned = cleaned.mean(axis=2)
    im = ax.imshow(mean_cleaned, cmap="viridis", origin="lower", aspect="auto")

    ax.set(
        xticks=range(len(AGENT_COUNTS)),
        xticklabels=AGENT_COUNTS,
        yticks=range(len(DIRTY_PROBS)),
        yticklabels=[f"{p:.2f}" for p in DIRTY_PROBS],
        xlabel="Number of agents",
        ylabel="Dirty probability",
        title=f"Mean fraction cleaned\n{subtitle}"
    )

    # Show coverage values inside each cell
    threshold = mean_cleaned.min() + (mean_cleaned.max() - mean_cleaned.min()) / 2

    for i in range(len(DIRTY_PROBS)):
        for j in range(len(AGENT_COUNTS)):
            v = mean_cleaned[i, j]
            ax.text(
                j, i, f"{v:.3f}",
                ha="center", va="center",
                color="black" if v > threshold else "white"
            )

    fig2.colorbar(im, ax=ax, label="Fraction cleaned")
    fig2.tight_layout()
    fig2.savefig("heatmap.png", dpi=150)

    # Plot 3: Cleaning efficiency vs number of agents
    fig3, ax = plt.subplots(figsize=(7, 5))

    for i, p in enumerate(DIRTY_PROBS):
        ax.errorbar(
            AGENT_COUNTS,
            efficiency[i].mean(axis=1),
            yerr=efficiency[i].std(axis=1),
            marker="o", capsize=3,
            color=colors[i], label=f"{p:.2f}"
        )

    ax.set(
        xlabel="Number of agents",
        ylabel="Fraction cleaned per 1000 moves",
        title=f"Efficiency (mean ± std)\n{subtitle}",
        xticks=AGENT_COUNTS
    )
    ax.legend(title="Dirty prob.")
    ax.grid(alpha=0.3)
    fig3.tight_layout()
    fig3.savefig("efficiency.png", dpi=150)

    # Display all plots
    plt.show()


if __name__ == "__main__":
    moves, cleaned = run_experiments()
    print_summary(moves, cleaned)
    save_csv(moves, cleaned)
    plot_results(moves, cleaned)
