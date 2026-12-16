#!/bin/sh
set -eu

source_root=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
test_parent=$(CDPATH= cd -- "${TMPDIR:-/tmp}" && pwd -P)
test_root=$(mktemp -d "$test_parent/git-hooks-test.XXXXXX")
test_root=$(CDPATH= cd -- "$test_root" && pwd -P)
case "$test_root" in
    "$test_parent"/git-hooks-test.*) ;;
    *) printf 'Unexpected test directory; refusing cleanup.\n' >&2; exit 1 ;;
esac
trap 'rm -rf "$test_root"' EXIT HUP INT TERM

# Clear repository context so this works even when invoked from a Git hook.
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE GIT_COMMON_DIR
git init -q "$test_root"
cd "$test_root"
git config user.name 'Hook test'
git config user.email 'hook-test@example.invalid'
git config commit.gpgsign false
git config core.autocrlf false
mkdir .githooks scripts
cp "$source_root/.githooks/commit-msg" .githooks/commit-msg
cp "$source_root/scripts/setup-git-hooks.sh" scripts/setup-git-hooks.sh
sh scripts/setup-git-hooks.sh

assert_subject() {
    actual=$(git log -1 --format=%s)
    [ "$actual" = "$1" ] || { printf 'Expected: %s\nActual: %s\n' "$1" "$actual" >&2; exit 1; }
    printf 'PASS: %s\n' "$2"
}

git checkout -qb feat/S15P31A206-123-fe-login
git commit -q --allow-empty -m 'feat(auth): 로그인 구현' -m '본문은 그대로 유지'
assert_subject 'feat(auth): 로그인 구현 (S15P31A206-123)' 'append key and preserve Korean'
[ "$(git log -1 --format=%b)" = '본문은 그대로 유지' ]

git commit -q --allow-empty -m 'fix: 수정 (S15P31A206-123)'
assert_subject 'fix: 수정 (S15P31A206-123)' 'no duplicate key'
git commit -q --allow-empty -m 'fix: 수정 (S15P31A206-456)'
assert_subject 'fix: 수정 (S15P31A206-456)' 'preserve explicitly supplied key'
git commit -q --allow-empty -m 'fixup! feat(auth): 로그인 구현'
assert_subject 'fixup! feat(auth): 로그인 구현' 'preserve autosquash subject'

git commit -q --allow-empty -m 'docs: 수정'
git commit -q --amend --no-edit --allow-empty
assert_subject 'docs: 수정 (S15P31A206-123)' 'amend does not duplicate key'

cat > editor.sh <<'EDITOR'
#!/bin/sh
printf 'test: 편집기로 입력\n\n본문\n' > "$1"
EDITOR
chmod +x editor.sh
GIT_EDITOR='./editor.sh' git commit -q --allow-empty
assert_subject 'test: 편집기로 입력 (S15P31A206-123)' 'editor-based commits'

git checkout -qb main
git commit -q --allow-empty -m 'chore: 일반 커밋'
assert_subject 'chore: 일반 커밋' 'main has no inferred key'
git checkout -qb chore/no-task
git commit -q --allow-empty -m 'chore: 일반 커밋'
assert_subject 'chore: 일반 커밋' 'branch without a key'
git checkout -qb feat/XS15P31A206-123-invalid
git commit -q --allow-empty -m 'chore: 일반 커밋'
assert_subject 'chore: 일반 커밋' 'reject partial branch key'

git checkout -qb docs/S15P31A206-8-guide
git commit -q --allow-empty -m 'docs: 가이드 작성'
assert_subject 'docs: 가이드 작성 (S15P31A206-8)' 'branch key changes with task'
git checkout -q --detach
git commit -q --allow-empty -m 'chore: 분리된 HEAD'
assert_subject 'chore: 분리된 HEAD' 'detached HEAD'

git checkout -q feat/S15P31A206-123-fe-login
git merge -q --no-ff main -m 'Merge branch main'
assert_subject 'Merge branch main' 'preserve actual merge commits'

# Installation must preserve an existing hook setup.
git config core.hooksPath existing-hooks
if sh scripts/setup-git-hooks.sh 2>/dev/null; then
    printf 'Installer unexpectedly overwrote existing hooksPath.\n' >&2
    exit 1
fi
[ "$(git config core.hooksPath)" = 'existing-hooks' ]
printf 'PASS: existing hook setup preserved\nAll Git hook checks passed.\n'
