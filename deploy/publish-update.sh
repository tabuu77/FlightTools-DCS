#!/usr/bin/env bash
# Runs ON the web server, called by the Release workflow (publish) or the Promote workflow (promote).
# Same scheme as Open Hangar. Layout (outside the website folder, so site changes never wipe it):
#   ~/dcsflighttools_updates/beta/      newest builds, for testers
#   ~/dcsflighttools_updates/stable/    builds promoted by hand
#   ~/dcsflighttools_updates/incoming/  uploads land here first (never served)
# "link <website folder>" (run once) serves beta/ and stable/ at <site>/dcs-flight-tools/updates/ through symlinks.
# The app trusts latest.json only if latest.json.sig verifies against a key built into it, so this server never
# holds anything that could make Flight Tools install something.
set -euo pipefail

ROOT="$HOME/dcsflighttools_updates"
MODE="${1:?publish, promote or link}"
HERE="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$ROOT/beta" "$ROOT/stable" "$ROOT/incoming"
chmod 700 "$ROOT/incoming"

# Only our own installer names and the list, never paths.
check_name() { [[ "$1" =~ ^(latest\.json|latest\.json\.sig|FlightTools-(Setup|Update)-[0-9]+(\.[0-9]+){1,3}\.exe)$ ]] || { echo "Refusing file name: $1" >&2; exit 1; }; }

# Installer names in a list and its version (tolerates spaces after the colons).
file_names() { grep -oE '"file" *: *"[^"]*"' "$1" | sed -E 's/.*"([^"]*)"$/\1/' || true; }
version_of() { grep -oE '"version" *: *"[^"]*"' "$1" | head -1 | sed -E 's/.*"([^"]*)"$/\1/' || true; }

# The lane's .htaccess (only our files served, no listing, list never cached) and readable files.
finish() {
  cp -f "$HERE/updates.htaccess" "$1/.htaccess"
  find "$1" -maxdepth 1 -type f \( -name '*.exe' -o -name 'latest.json*' -o -name '.htaccess' \) -exec chmod 644 {} +
}

# Remove installers the lane's list no longer names, once they are a day old (so a download under way can finish).
prune() {
  local named
  named=$(file_names "$1/latest.json")
  find "$1" -maxdepth 1 -type f -name 'FlightTools-*.exe' -mmin +1440 | while read -r f; do
    grep -qxF "$(basename "$f")" <<<"$named" || rm -f "$f"
  done
}

case "$MODE" in
  publish)
    IN="$ROOT/incoming"
    for f in "$IN"/*; do check_name "$(basename "$f")"; done
    [ -f "$IN/latest.json" ] && [ -f "$IN/latest.json.sig" ] || { echo "Missing latest.json or its signature" >&2; exit 1; }
    for f in $(file_names "$IN/latest.json"); do
      check_name "$f"
      [ -f "$IN/$f" ] || { echo "latest.json names $f, which was not uploaded" >&2; exit 1; }
      # Never replace an installer already published under the same name (Cloudflare may have cached it).
      [ ! -e "$ROOT/beta/$f" ] || { echo "$f already exists in beta; every build needs a new version" >&2; exit 1; }
    done
    # Installers first, then the signed list, so the list never names a file that isn't there yet.
    chmod 644 "$IN"/*
    find "$IN" -maxdepth 1 -type f -name 'FlightTools-*.exe' -exec mv -f {} "$ROOT/beta/" \;
    mv -f "$IN/latest.json.sig" "$ROOT/beta/latest.json.sig.new"
    mv -f "$IN/latest.json" "$ROOT/beta/latest.json.new"
    mv -f "$ROOT/beta/latest.json.sig.new" "$ROOT/beta/latest.json.sig"
    mv -f "$ROOT/beta/latest.json.new" "$ROOT/beta/latest.json"
    prune "$ROOT/beta"
    finish "$ROOT/beta"
    echo "Published to beta: $(version_of "$ROOT/beta/latest.json")"
    ;;
  promote)
    # Copy the current beta build to stable. The signature still matches: the list is copied byte for byte.
    [ -f "$ROOT/beta/latest.json" ] || { echo "Nothing in beta yet" >&2; exit 1; }
    for f in $(file_names "$ROOT/beta/latest.json"); do
      check_name "$f"
      cp -f "$ROOT/beta/$f" "$ROOT/stable/$f"
    done
    cp -f "$ROOT/beta/latest.json.sig" "$ROOT/stable/latest.json.sig.new"
    cp -f "$ROOT/beta/latest.json" "$ROOT/stable/latest.json.new"
    mv -f "$ROOT/stable/latest.json.sig.new" "$ROOT/stable/latest.json.sig"
    mv -f "$ROOT/stable/latest.json.new" "$ROOT/stable/latest.json"
    prune "$ROOT/stable"
    finish "$ROOT/stable"
    echo "Promoted to stable: $(version_of "$ROOT/stable/latest.json")"
    ;;
  link)
    SITE="${2:?website folder, e.g. ~/domains/downloads.openhangar.net/public_html}"
    [ -d "$SITE" ] || { echo "No such folder: $SITE" >&2; exit 1; }
    mkdir -p "$SITE/dcs-flight-tools/updates"
    for lane in beta stable; do
      ln -sfn "$ROOT/$lane" "$SITE/dcs-flight-tools/updates/$lane"
      finish "$ROOT/$lane"
    done
    # Installer downloads go through the counter (count/index.php), which tallies them and hands over the same file.
    # latest.json and its signature are served directly, as before.
    cat > "$SITE/dcs-flight-tools/updates/.htaccess" <<'HTA'
Options -Indexes
<IfModule mod_rewrite.c>
  RewriteEngine On
  RewriteRule ^(beta|stable)/(FlightTools-(Setup|Update)-[0-9]+(\.[0-9]+){1,3}\.exe)$ /dcs-flight-tools/count/index.php?lane=$1&file=$2 [L]
</IfModule>
HTA
    chmod 644 "$SITE/dcs-flight-tools/updates/.htaccess"
    # The public download page (reads beta/latest.json and links its full installer).
    for f in index.html page.js page.css; do cp -f "$HERE/download-page/$f" "$SITE/dcs-flight-tools/$f"; done
    cp -f "$HERE/download-page/htaccess" "$SITE/dcs-flight-tools/.htaccess"
    chmod 644 "$SITE/dcs-flight-tools/index.html" "$SITE/dcs-flight-tools/page.js" "$SITE/dcs-flight-tools/page.css" "$SITE/dcs-flight-tools/.htaccess"
    # The feedback inbox: the script is served, the messages are kept outside the website folder.
    INBOX="$HOME/dcsflighttools_feedback"
    mkdir -p "$INBOX" "$SITE/dcs-flight-tools/feedback"
    chmod 700 "$INBOX"
    cp -f "$HERE/feedback/index.php" "$SITE/dcs-flight-tools/feedback/index.php"
    cp -f "$HERE/feedback/htaccess" "$SITE/dcs-flight-tools/feedback/.htaccess"
    printf "<?php return '%s';\n" "$INBOX" > "$SITE/dcs-flight-tools/feedback/config.php"
    chmod 644 "$SITE/dcs-flight-tools/feedback/index.php" "$SITE/dcs-flight-tools/feedback/.htaccess" "$SITE/dcs-flight-tools/feedback/config.php"
    # The owner's private feedback page. Locked by Cloudflare Access AND by its own check of the Access sign-in; it
    # stays locked until inbox-access.json (team, audience, allowed email) exists in the inbox folder.
    mkdir -p "$SITE/dcs-flight-tools/inbox"
    cp -f "$HERE/inbox/index.php" "$SITE/dcs-flight-tools/inbox/index.php"
    cp -f "$HERE/inbox/inbox.css" "$SITE/dcs-flight-tools/inbox/inbox.css"
    cp -f "$HERE/inbox/htaccess" "$SITE/dcs-flight-tools/inbox/.htaccess"
    printf "<?php return '%s';\n" "$INBOX" > "$SITE/dcs-flight-tools/inbox/config.php"
    chmod 644 "$SITE/dcs-flight-tools/inbox/index.php" "$SITE/dcs-flight-tools/inbox/inbox.css" "$SITE/dcs-flight-tools/inbox/.htaccess" "$SITE/dcs-flight-tools/inbox/config.php"
    # The download counter: the script is served, the tally is kept outside the website folder.
    STATS="$HOME/dcsflighttools_stats"
    mkdir -p "$STATS" "$SITE/dcs-flight-tools/count"
    chmod 700 "$STATS"
    cp -f "$HERE/count/index.php" "$SITE/dcs-flight-tools/count/index.php"
    cp -f "$HERE/count/htaccess" "$SITE/dcs-flight-tools/count/.htaccess"
    printf "<?php return ['updates' => '%s', 'stats' => '%s'];\n" "$ROOT" "$STATS" > "$SITE/dcs-flight-tools/count/config.php"
    chmod 644 "$SITE/dcs-flight-tools/count/index.php" "$SITE/dcs-flight-tools/count/.htaccess" "$SITE/dcs-flight-tools/count/config.php"
    # The site's front page (replaces the host's "Coming soon" placeholder). Only index.html and home.css are written;
    # nothing else in the website folder is touched.
    cp -f "$HERE/site-home/index.html" "$SITE/index.html"
    cp -f "$HERE/site-home/home.css" "$SITE/home.css"
    chmod 644 "$SITE/index.html" "$SITE/home.css"
    [ ! -e "$SITE/index.php" ] || echo "::warning::$SITE has an index.php, which may show instead of the new front page."
    echo "Serving beta and stable at $SITE/dcs-flight-tools/updates/"
    ;;
  *)
    echo "Unknown mode $MODE" >&2; exit 1 ;;
esac
