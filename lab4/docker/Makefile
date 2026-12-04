# ============================================================
# JobProvider Docker Makefile
# Использование:
#   make env              — собрать .env (по умолчанию Development)
#   make env ENV=Production
#   make up               — собрать .env и запустить
#   make down             — остановить
#   make logs             — логи
# ============================================================

ENV ?= Development
COMPOSE_FILE := docker-compose.yaml
ENV_FILE := .env
DEFAULTS_DIR := defaults

.PHONY: env up down logs ps clean

# Собирает .env из слоёв:
# 1. defaults/.env.defaults  (базовые)
# 2. defaults/.env.postgres  (дефолты postgres)
# 3. defaults/.env.clickhouse(дефолты clickhouse)
# 4. defaults/.env.redis     (дефолты redis)
# 5. .env.$(ENV)             (переопределения окружения)
# 6. .env.local              (локальные секреты, если есть)
# Поздние файлы переопределяют ранние.
env:
	@echo "==> Building $(ENV_FILE) for ENV=$(ENV)..."
	@cat $(DEFAULTS_DIR)/.env.defaults \
	     $(DEFAULTS_DIR)/.env.postgres \
	     $(DEFAULTS_DIR)/.env.clickhouse \
	     $(DEFAULTS_DIR)/.env.redis \
	     .env.$(ENV) \
	     $(wildcard .env.local) \
	     | grep -v '^\s*#' | grep -v '^\s*$$' \
	     | awk -F= '!seen[$$1]++ { lines[NR]=$$0 } { data[$$1]=$$0 } END { for (i=1; i<=NR; i++) if (lines[i] != "") print data[substr(lines[i],1,index(lines[i],"=")-1)] }' \
	     > $(ENV_FILE)
	@echo "==> $(ENV_FILE) created:"
	@cat $(ENV_FILE)

up: env
	docker compose -f $(COMPOSE_FILE) --env-file $(ENV_FILE) up -d --build

down:
	docker compose -f $(COMPOSE_FILE) --env-file $(ENV_FILE) down

logs:
	docker compose -f $(COMPOSE_FILE) --env-file $(ENV_FILE) logs -f

ps:
	docker compose -f $(COMPOSE_FILE) --env-file $(ENV_FILE) ps

clean: down
	docker volume rm $$(docker volume ls -q --filter name=jobprovider) 2>/dev/null || true
	rm -f $(ENV_FILE)