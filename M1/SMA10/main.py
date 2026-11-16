from model import Model


N_STEPS = 150
M = 50
N = 50
N_AGENTS = 20
DIRTY_PROB = 0.05
X = 10
if __name__ == "__main__":
    results = []

    for i in range(5): #changing probability
        for j in range(5):
            average_moves = 0
            average_covered = 0.0
            for z in range(X):
                model = Model(n_agents=N_AGENTS, d_p=DIRTY_PROB)
                model.run_for(N_STEPS)
                moves, covered = model.final_stats()
                average_moves += moves
                average_covered += covered
            average_moves /= X
            average_covered /= X
            results.append((N_AGENTS, DIRTY_PROB,average_moves, average_covered))

            N_AGENTS += 20
        DIRTY_PROB += 0.05
        N_AGENTS = 20

    for i in results:
        print(f"AGENTS: {i[0]} | DIRTY PROB : { '%.2f' % i[1]} | AVG_MOVES: { '%.3f' %i[2]} | AVG_CLEANED: { '%.3f' %i[3]}")

