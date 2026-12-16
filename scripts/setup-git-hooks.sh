#!/bin/sh
set -eu

repo_root=$(git rev-parse --show-toplevel)
cd "$repo_root"
hook_path=$(git config --get core.hooksPath || true)
if [ -n "$hook_path" ] && [ "$hook_path" != '.githooks' ]; then
    printf 'Existing hooksPath (%s) was preserved. Integrate the Jira hook with your current hooks first.\n' "$hook_path" >&2
    exit 1
fi

# Redirecting hooksPath must not silently bypass hooks in the default directory.
if [ -z "$hook_path" ]; then
    default_hooks=$(git rev-parse --git-path hooks)
    for existing_hook in "$default_hooks"/*; do
        [ -f "$existing_hook" ] || continue
        case "$existing_hook" in *.sample) continue ;; esac
        printf 'Existing default hook (%s) was preserved. Integrate the Jira hook with your current hooks first.\n' "$existing_hook" >&2
        exit 1
    done
fi

[ -f .githooks/commit-msg ] || { printf 'Jira commit hook not found.\n' >&2; exit 1; }
chmod +x .githooks/commit-msg
git config --local core.hooksPath .githooks
printf 'Jira issue key auto-append enabled for this checkout.\n'
