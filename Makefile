CONFIG ?= Release

export CONFIG

.DEFAULT_GOAL := help
.PHONY: help install build run publish clean test perft check format match elo

# `make publish` opens a picker; `make publish RID=linux-x64` skips it.
publish:
	@bash cli.sh publish $(RID)

# `make match OLD=v1.0.0` plays the working tree against that release; NEW=<version>, GAMES and TC are optional.
match:
	@GAMES=$(GAMES) TC=$(TC) bash cli.sh match $(OLD) $(NEW)

# `make elo` rates the working tree against Stockfish at ELO (default 1800); GAMES and TC are optional.
elo:
	@ELO=$(ELO) GAMES=$(GAMES) TC=$(TC) bash cli.sh elo

help install build run clean test perft check format:
	@bash cli.sh $@
