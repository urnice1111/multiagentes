
from model import Model

# Simulation settings
N_STEPS = 150
M = 50
N = 50
N_AGENTS = 20
DIRTY_PROB = 0.05
X = 10  # Number of runs per configuration

if __name__ == "__main__":
    results = []

    # Test 5 dirt probabilities and 5 agent counts
    for i in range(5):
        for j in range(5):
            average_moves = 0
            average_covered = 0.0

            # Run each configuration 10 times
            for z in range(X):
                model = Model(n_agents=N_AGENTS, d_p=DIRTY_PROB)
                model.run_for(N_STEPS)

                # Get results from the simulation
                moves, covered = model.final_stats()
                average_moves += moves
                average_covered += covered

            # Calculate averages
            average_moves /= X
            average_covered /= X

            results.append((N_AGENTS, DIRTY_PROB, average_moves, average_covered))

            N_AGENTS += 20

        # Increase dirt probability and reset agents
        DIRTY_PROB += 0.05
        N_AGENTS = 20

    # Print all results
    for i in results:
        print(f"AGENTS: {i[0]} | DIRTY PROB : {'%.2f' % i[1]} | AVG_MOVES: {'%.3f' % i[2]} | AVG_CLEANED: {'%.3f' % i[3]}")
