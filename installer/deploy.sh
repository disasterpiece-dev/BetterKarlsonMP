#!/usr/bin/env bash
# Publishes the client you just built (build/KMP) to the "deploy" branch of this repo on GitHub.
# Everyone's game downloads it the next time they click KarlsonMP (see Preloader/UpdateConfig.cs).
#
#   bash installer/deploy.sh               (asks before pushing)
#   bash installer/deploy.sh --yes         (doesn't ask)
#   bash installer/deploy.sh --beta        (pushes to "deploy-beta" instead: only players with
#                                           update-channel.txt = beta, or "updatechannel beta" in the console, get it)
#   bash installer/deploy.sh --promote     (copies what's on deploy-beta to deploy, byte for byte: everyone gets
#                                           exactly the build you tested on beta, no build needed)
set -euo pipefail

FILES=(KarlsonMP.dll Preloader.dll RiptideNetworking.dll karlsonmp.bundle)
YES=0
BRANCH=deploy
PROMOTE=0
for a in "$@"; do
    case "$a" in
        --yes|-y) YES=1;;
        --beta) BRANCH=deploy-beta;;
        --promote) PROMOTE=1;;
        *) echo "unknown option: $a (use --yes, --beta or --promote)" >&2; exit 1;;
    esac
done
[ "$PROMOTE" = 1 ] && [ "$BRANCH" = deploy-beta ] && { echo "--promote copies deploy-beta to deploy, it can't go with --beta" >&2; exit 1; }

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BUILD="$ROOT/build/KMP"
die() { echo "error: $*" >&2; exit 1; }

command -v git >/dev/null || die "git isn't installed"
git -C "$ROOT" rev-parse --git-dir >/dev/null 2>&1 || die "$ROOT isn't a git repo"
git -C "$ROOT" remote get-url origin >/dev/null 2>&1 || die "this repo has no 'origin' remote (the GitHub repo to push to)"
if [ "$PROMOTE" = 1 ]; then
    git -C "$ROOT" ls-remote --exit-code --heads origin deploy-beta >/dev/null 2>&1 || die "there's no deploy-beta branch to promote (deploy with --beta first)"
    git -C "$ROOT" fetch -q origin +refs/heads/deploy-beta:refs/kmp/promote-beta
else
    for f in "${FILES[@]}"; do [ -f "$BUILD/$f" ] || die "$BUILD/$f is missing. Build the client first (README, section 3.1)."; done
fi
if command -v sha256sum >/dev/null; then sha() { sha256sum "$1" | cut -d' ' -f1; }
else sha() { shasum -a 256 "$1" | cut -d' ' -f1; }; fi

WORK="$(mktemp -d)"
cleanup() { git -C "$ROOT" worktree remove --force "$WORK" >/dev/null 2>&1 || true; rm -rf "$WORK"; }
trap cleanup EXIT

echo "Getting the $BRANCH branch..."
if git -C "$ROOT" ls-remote --exit-code --heads origin "$BRANCH" >/dev/null 2>&1; then
    git -C "$ROOT" fetch -q origin "$BRANCH"
    git -C "$ROOT" worktree add -q --force -B "$BRANCH" "$WORK" FETCH_HEAD
else
    echo "(no $BRANCH branch yet, making one)"
    git -C "$ROOT" worktree add -q --force --detach "$WORK"
    git -C "$WORK" checkout -q --orphan "$BRANCH"
    git -C "$WORK" rm -rfq . >/dev/null 2>&1 || true
    git -C "$WORK" clean -fdxq
fi

rm -rf "$WORK/files"; mkdir -p "$WORK/files"
if [ "$PROMOTE" = 1 ]; then
    echo "Copying the beta build ($(git -C "$ROOT" log -1 --format='%s' refs/kmp/promote-beta))..."
    git -C "$WORK" checkout -q refs/kmp/promote-beta -- files hashmap
    git -C "$ROOT" update-ref -d refs/kmp/promote-beta
    # check the copy against its hashmap, so a broken beta branch never reaches everyone
    while IFS=: read -r f h; do
        [ -n "$f" ] || continue
        [ "$(sha "$WORK/files/$f")" = "$h" ] || die "files/$f on deploy-beta doesn't match its hash, not promoting"
    done < "$WORK/hashmap"
else
    : > "$WORK/hashmap"
    for f in "${FILES[@]}"; do
        cp "$BUILD/$f" "$WORK/files/$f"
        echo "$f:$(sha "$WORK/files/$f")" >> "$WORK/hashmap"
    done
fi
cat > "$WORK/README.md" <<TXT
# $BRANCH branch

Made by \`installer/deploy.sh\` / \`installer/deploy.ps1\`, don't edit by hand.
The KarlsonMP Preloader downloads \`hashmap\` (one \`file:sha256\` per line) and the changed files from \`files/\` when the game starts.
TXT

git -C "$WORK" add -A
if git -C "$WORK" diff --cached --quiet; then
    echo "Nothing changed since the last deploy, nothing to push."
    exit 0
fi
echo
echo "Files going out:"
sed 's/^/  /' "$WORK/hashmap"
echo
git -C "$WORK" commit -q -m "Deploy ($BRANCH) $(date -u '+%Y-%m-%d %H:%M UTC')"
if [ "$YES" != 1 ]; then
    if [ "$BRANCH" = deploy ]; then WHO="Everyone's game"; else WHO="Every beta player's game"; fi
    read -r -p "Push this to $BRANCH? $WHO will download it next time they start KarlsonMP. [y/N] " ans
    case "$ans" in y|Y|yes|YES) ;; *) echo "Not pushed."; exit 1;; esac
fi
git -C "$WORK" push -q origin "$BRANCH"
echo "Deployed to $BRANCH. Players on that channel get it the next time they click KarlsonMP."
