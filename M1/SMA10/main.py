from model import Model


N_STEPS = 100
M = 50
N = 50
N_AGENTS = 100
DIRTY_PROB = 0.05

if __name__ == "__main__":
    model = Model(n_agents=N_AGENTS, n=N, m=M, d_p=DIRTY_PROB)
    model.run_for(N_STEPS)
    model.final_stats()