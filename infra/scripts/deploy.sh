#!/bin/sh
# Deploys this clone's branch to its own stack on this server. Jenkins runs it through SSH keys limited to this command.
# The production clone (~/S15P31A206) follows master with the defaults; the test clone sets DEPLOY_BRANCH,
# COMPOSE_PROJECT_NAME, API_PORT and DB_PORT in its infra/.env. The last commit that passed readiness is kept in
# $HOME/.<project>-deployed, so a failed deploy is retried on the next run even though the clone already moved.
# Rebuilds only when backend or infra changed since that commit.
set -eu

repo=$(cd "$(dirname "$0")/../.." && pwd)

# Reads one key from infra/.env without sourcing it, so secrets there are never evaluated.
setting() {
    value=$(sed -n "s/^$1=//p" "$repo/infra/.env" 2>/dev/null | tail -n 1)
    echo "${value:-$2}"
}

branch=$(setting DEPLOY_BRANCH master)
project=$(setting COMPOSE_PROJECT_NAME noddsay)
# Overrides infra/.env, so compose always resolves the same stack as this script.
export COMPOSE_PROJECT_NAME="$project"
image="$project-api"
state="$HOME/.$project-deployed"
backup_dir="$HOME/backups/db"
[ "$project" = noddsay ] || backup_dir="$HOME/backups/$project-db"

fail() {
    echo "$(date -Is) deploy failed: $*" >&2
    return 1
}

main() {
    # A test clone whose .env lost COMPOSE_PROJECT_NAME must not replace production.
    [ "$branch" = master ] || [ "$project" != noddsay ] || fail "$branch cannot deploy to the noddsay stack"
    exec 9>"$HOME/.$project-deploy.lock"
    flock -n 9 || fail "another deploy is running"

    cd "$repo"
    [ "$(git symbolic-ref -q --short HEAD)" = "$branch" ] || fail "clone is not on $branch"
    git diff --quiet HEAD || fail "clone has local changes"
    # fd 9 is closed for git so background maintenance does not hold the lock.
    git fetch -q origin "$branch" 9>&-
    target=$(git rev-parse "origin/$branch")
    git merge -q --ff-only "origin/$branch" 9>&-
    [ "$(git rev-parse HEAD)" = "$target" ] || fail "clone is ahead of origin/$branch"

    deployed=$(cat "$state" 2>/dev/null || true)
    if [ "$deployed" = "$target" ]; then
        echo "$(date -Is) deploy skip: already at $target"
        return 0
    fi
    if [ -n "$deployed" ] && git diff --quiet "$deployed" "$target" -- backend infra; then
        echo "$target" > "$state"
        echo "$(date -Is) deploy skip: $deployed -> $target has no backend or infra change"
        return 0
    fi

    cd infra
    # Every container, volume and network name must belong to this project, so a bad merge cannot reuse another stack's DB.
    config=$(docker compose config)
    for name in $(printf '%s\n' "$config" | sed -n 's/^ *\(name\|container_name\): //p'); do
        case "$name" in "$project" | "$project"[-_]*) ;; *) fail "compose uses $name outside $project" ;; esac
    done
    old=$(docker image inspect -f '{{.Id}}' "$image:latest" 2>/dev/null || true)
    # With Docker's containerd image store, once the build moves :latest the old image has no name left and can no
    # longer be tagged by ID. Name it first; :previous may take it below.
    [ -z "$old" ] || docker tag "$image:latest" "$image:build-base"
    # Build while the old API keeps serving.
    docker compose build
    new=$(docker image inspect -f '{{.Id}}' "$image:latest")
    good=$(docker image inspect -f '{{.Id}}' "$image:deployed" 2>/dev/null || true)
    # :deployed is the last image that passed readiness; :previous is the good image before it, kept for rollback.
    # Failed or identical (cached) builds never move :previous.
    if [ -n "$good" ] && [ "$good" != "$new" ]; then
        docker tag "$image:deployed" "$image:previous"
    elif [ -z "$good" ] && [ -n "$old" ] && [ "$old" != "$new" ] \
        && ! docker image inspect "$image:previous" >/dev/null 2>&1; then
        docker tag "$image:build-base" "$image:previous"
    fi
    # The helper name is no longer needed. If the running API's image has no other name, Docker refuses and the
    # name stays until the next run moves it.
    [ -z "$old" ] || docker image rm "$image:build-base" >/dev/null 2>&1 || true
    # Creates the DB of a new stack for the backup; an existing DB is not changed before it.
    docker compose up -d --wait --no-recreate db
    # Back up right before Flyway migrates on start.
    DB_CONTAINER="$project-db" BACKUP_DIR="$backup_dir" "$repo/infra/scripts/backup-db.sh"
    docker compose up -d

    deadline=$(($(date +%s) + 180))
    # The published port comes from compose, so readiness always checks this stack's API.
    until port=$(docker compose port api 8080 2>/dev/null) \
        && curl -fsS -m 5 "http://$port/actuator/health/readiness" >/dev/null 2>&1; do
        if [ "$(date +%s)" -ge "$deadline" ]; then
            docker compose logs --no-color --tail 80 api >&2
            fail "API not ready 3 minutes after start ($target)"
        fi
        sleep 5
    done
    docker tag "$image:latest" "$image:deployed"
    echo "$target" > "$state"
    echo "$(date -Is) deploy ok ${deployed:-none} -> $target"
}

# The whole call stays on one line: git may replace this file while it runs.
main "$@"; exit $?
