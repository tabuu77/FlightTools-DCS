<?php
// Flight Tools private feedback page. Put here by deploy/publish-update.sh; don't edit on the server.
//
// Shows the messages players sent from the app's Feedback tab, newest first, with a Reply link that opens the owner's
// own email (this page never sends mail) and buttons to mark a message replied or done.
//
// Locked twice:
//   1. Cloudflare Access sits in front of this folder and only lets the owner's email address through.
//   2. This script checks the Access sign-in itself (the signed Cf-Access-Jwt-Assertion token: RS256 signature against
//      Cloudflare's published keys, issuer, audience, expiry and the allowed email). So reaching the server directly,
//      around Cloudflare, gets nothing. With no access settings on the server, the page stays locked for everyone.
// Player text is untrusted: everything shown is HTML-escaped, and a strict Content-Security-Policy allows no scripts.
declare(strict_types=1);

header_remove('X-Powered-By');
header('Cache-Control: no-store');
header('X-Content-Type-Options: nosniff');
header('X-Frame-Options: DENY');
header('Referrer-Policy: same-origin');
header("Content-Security-Policy: default-src 'none'; style-src 'self'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'");

function h(string $s): string { return htmlspecialchars($s, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8'); }

function page(string $title, string $body, int $code = 200): void
{
    http_response_code($code);
    header('Content-Type: text/html; charset=utf-8');
    echo '<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">'
        . '<meta name="robots" content="noindex,nofollow"><title>' . h($title) . '</title><link rel="stylesheet" href="inbox.css"></head><body>'
        . $body . '</body></html>';
    exit;
}

function locked(): void
{
    page('Locked', '<div class="locked"><h1>Locked</h1><p>This page is private.</p></div>', 403);
}

$dir = @include __DIR__ . '/config.php';    // written by publish-update.sh: the inbox folder outside public_html
if (!is_string($dir) || !is_dir($dir)) locked();

// ---------------------------------------------------------------- who is this? (Cloudflare Access sign-in)

$cfg = is_file($dir . '/inbox-access.json') ? json_decode((string)file_get_contents($dir . '/inbox-access.json'), true) : null;
if (!is_array($cfg) || !preg_match('/^[a-z0-9-]{1,63}$/', (string)($cfg['team'] ?? ''))
    || !preg_match('/^[a-f0-9]{64}$/', (string)($cfg['aud'] ?? '')) || empty($cfg['emails']) || !is_array($cfg['emails'])) locked();
$team = (string)$cfg['team'];
$issuer = "https://$team.cloudflareaccess.com";
$allowed = array_map(fn($e) => strtolower(trim((string)$e)), $cfg['emails']);

function b64url(string $s): string|false { return base64_decode(strtr($s, '-_', '+/') . str_repeat('=', (4 - strlen($s) % 4) % 4), true); }

function fetch_certs(string $issuer): ?array
{
    $url = $issuer . '/cdn-cgi/access/certs';
    $raw = false;
    if (function_exists('curl_init')) {
        $c = curl_init($url);
        curl_setopt_array($c, [CURLOPT_RETURNTRANSFER => true, CURLOPT_TIMEOUT => 8, CURLOPT_FOLLOWLOCATION => false,
            CURLOPT_PROTOCOLS => CURLPROTO_HTTPS, CURLOPT_SSL_VERIFYPEER => true]);
        $raw = curl_exec($c);
        if (curl_getinfo($c, CURLINFO_HTTP_CODE) !== 200) $raw = false;
        curl_close($c);
    } else {
        $raw = @file_get_contents($url, false, stream_context_create(['http' => ['timeout' => 8, 'follow_location' => 0]]));
    }
    $j = is_string($raw) ? json_decode($raw, true) : null;
    if (!is_array($j) || !is_array($j['public_certs'] ?? null)) return null;
    $keys = [];
    foreach ($j['public_certs'] as $pc)
        if (is_string($pc['kid'] ?? null) && is_string($pc['cert'] ?? null)) $keys[$pc['kid']] = $pc['cert'];
    return $keys ?: null;
}

function signed_in_email(string $dir, string $issuer, string $aud, array $allowed): ?string
{
    $jwt = (string)($_SERVER['HTTP_CF_ACCESS_JWT_ASSERTION'] ?? '');
    if ($jwt === '' || strlen($jwt) > 8192) return null;
    $parts = explode('.', $jwt);
    if (count($parts) !== 3) return null;
    $head = json_decode((string)b64url($parts[0]), true);
    $claims = json_decode((string)b64url($parts[1]), true);
    $sig = b64url($parts[2]);
    if (!is_array($head) || !is_array($claims) || $sig === false) return null;
    if (($head['alg'] ?? '') !== 'RS256' || !is_string($head['kid'] ?? null)) return null;

    // Cloudflare's signing keys, cached for an hour; fetched again at most once a minute when a new key id shows up.
    $cacheFile = $dir . '/.access-certs.json';
    $cache = is_file($cacheFile) ? (json_decode((string)file_get_contents($cacheFile), true) ?: []) : [];
    $keys = is_array($cache['keys'] ?? null) ? $cache['keys'] : [];
    $age = time() - (int)($cache['at'] ?? 0);
    if ($age > 3600 || (!isset($keys[$head['kid']]) && $age > 60)) {
        $fresh = fetch_certs($issuer);
        if ($fresh !== null) { $keys = $fresh; file_put_contents($cacheFile, json_encode(['at' => time(), 'keys' => $keys])); @chmod($cacheFile, 0600); }
        elseif ($age > 60) { file_put_contents($cacheFile, json_encode(['at' => time(), 'keys' => $keys])); }
    }
    $pem = $keys[$head['kid']] ?? null;
    if (!is_string($pem) || openssl_verify($parts[0] . '.' . $parts[1], $sig, $pem, OPENSSL_ALGO_SHA256) !== 1) return null;

    $now = time();
    if (($claims['iss'] ?? '') !== $issuer) return null;
    $auds = is_array($claims['aud'] ?? null) ? $claims['aud'] : [$claims['aud'] ?? ''];
    if (!in_array($aud, $auds, true)) return null;
    if (!is_int($claims['exp'] ?? null) || $claims['exp'] < $now - 30) return null;
    if (isset($claims['nbf']) && is_int($claims['nbf']) && $claims['nbf'] > $now + 30) return null;
    $email = strtolower((string)($claims['email'] ?? ''));
    return in_array($email, $allowed, true) ? $email : null;
}

$me = signed_in_email($dir, $issuer, (string)$cfg['aud'], $allowed);
if ($me === null) locked();

// ---------------------------------------------------------------- messages and their status

$inboxFile = $dir . '/feedback.jsonl';
$stateFile = $dir . '/inbox-state.json';
$salt = is_file($dir . '/.salt') ? (string)file_get_contents($dir . '/.salt') : '';
if ($salt === '') locked();
$token = hash_hmac('sha256', $me . '|inbox|' . gmdate('Y-m-d'), $salt);

function load_state(string $f): array { return is_file($f) ? (json_decode((string)file_get_contents($f), true) ?: []) : []; }

if (($_SERVER['REQUEST_METHOD'] ?? 'GET') === 'POST') {
    // Same-site form posts only, with this page's token.
    // Browsers may send "Origin: null" under a strict referrer policy, so the browser's own
    // Sec-Fetch-Site: same-origin is accepted too. The token is always required.
    $origin = (string)($_SERVER['HTTP_ORIGIN'] ?? '');
    $host = (string)($_SERVER['HTTP_HOST'] ?? '');
    $site = (string)($_SERVER['HTTP_SEC_FETCH_SITE'] ?? '');
    $sameSite = $origin === 'https://' . $host || (($origin === '' || $origin === 'null') && $site === 'same-origin');
    if (!$sameSite || !hash_equals($token, (string)($_POST['t'] ?? ''))) locked();
    $id = (string)($_POST['id'] ?? '');
    $to = (string)($_POST['to'] ?? '');
    if (preg_match('/^[a-f0-9]{12}$/', $id) && in_array($to, ['new', 'replied', 'done'], true)) {
        $lock = fopen($dir . '/.lock', 'c');
        if ($lock !== false && flock($lock, LOCK_EX)) {
            $state = load_state($stateFile);
            if ($to === 'new') unset($state[$id]); else $state[$id] = ['s' => $to, 'at' => time()];
            file_put_contents($stateFile, json_encode($state));
            @chmod($stateFile, 0600);
            flock($lock, LOCK_UN);
        }
    }
    $show = in_array($_POST['show'] ?? '', ['open', 'all', 'done'], true) ? $_POST['show'] : 'open';
    header('Location: ./?show=' . $show, true, 303);
    exit;
}

$state = load_state($stateFile);
$messages = [];
if (is_file($inboxFile)) {
    foreach (file($inboxFile, FILE_IGNORE_NEW_LINES | FILE_SKIP_EMPTY_LINES) ?: [] as $line) {
        $m = json_decode($line, true);
        if (is_array($m) && is_string($m['id'] ?? null)) $messages[] = $m;
    }
}
$messages = array_reverse($messages);   // newest first

$show = in_array($_GET['show'] ?? '', ['open', 'all', 'done'], true) ? $_GET['show'] : 'open';
$counts = ['open' => 0, 'done' => 0, 'all' => count($messages)];
foreach ($messages as $m) (($state[$m['id']]['s'] ?? 'new') === 'done') ? $counts['done']++ : $counts['open']++;

$tz = new DateTimeZone('America/Denver');
$out = '<header><h1>Flight Tools feedback</h1><span>Signed in as ' . h($me) . '</span><nav>';
foreach (['open' => 'To do', 'done' => 'Done', 'all' => 'All'] as $k => $label)
    $out .= '<a href="./?show=' . $k . '"' . ($show === $k ? ' class="on"' : '') . '>' . $label . ' (' . $counts[$k] . ')</a>';
$out .= '</nav></header><main>';

$shown = 0;
foreach ($messages as $m) {
    $id = (string)$m['id'];
    if (!preg_match('/^[a-f0-9]{12}$/', $id)) continue;
    $s = (string)($state[$id]['s'] ?? 'new');
    if ($show === 'open' && $s === 'done') continue;
    if ($show === 'done' && $s !== 'done') continue;
    $shown++;

    $when = '';
    try { $when = (new DateTimeImmutable((string)($m['received'] ?? 'now')))->setTimezone($tz)->format('D M j, Y g:i A'); } catch (Exception) { }
    $text = (string)($m['message'] ?? '');
    $contact = (string)($m['contact'] ?? '');
    $email = filter_var($contact, FILTER_VALIDATE_EMAIL) ? $contact : '';

    $out .= '<div class="card' . ($s === 'done' ? ' done' : '') . '"><div class="top">'
        . '<span class="kind">' . h((string)($m['kind'] ?? 'Other')) . '</span>'
        . '<span class="st ' . h($s) . '">' . ($s === 'new' ? 'New' : ($s === 'replied' ? 'Replied' : 'Done')) . '</span>'
        . '<span>' . h($when) . '</span></div>'
        . '<div class="msg">' . h($text) . '</div>'
        . '<div class="meta">From: ' . ($contact !== '' ? h($contact) : '<i>no contact given</i>')
        . ' &middot; App ' . h((string)($m['app'] ?? '?'))
        . (($m['aircraft'] ?? '') !== '' ? ' &middot; ' . h((string)$m['aircraft']) : '')
        . ' &middot; ' . h((string)($m['windows'] ?? '')) . '</div><div class="row">';

    if ($email !== '') {
        $subject = 'Re: your Flight Tools feedback';
        $quoted = preg_replace('/^/m', '> ', mb_substr($text, 0, 1500)) ?? '';
        $body = "Hi,\n\nThanks for your feedback on Flight Tools!\n\n\n\n---\nYou wrote:\n" . $quoted;
        $mailto = 'mailto:' . rawurlencode($email) . '?subject=' . rawurlencode($subject) . '&body=' . rawurlencode($body);
        $gmail = 'https://mail.google.com/mail/?view=cm&fs=1&to=' . rawurlencode($email) . '&su=' . rawurlencode($subject) . '&body=' . rawurlencode($body);
        $out .= '<a class="btn" href="' . h($gmail) . '" target="_blank" rel="noopener noreferrer">Reply in Gmail</a>'
            . '<a class="btn" href="' . h($mailto) . '">Reply in my email app</a>';
    }
    foreach (['replied' => 'Mark replied', 'done' => 'Mark done', 'new' => 'Mark new'] as $to => $label) {
        if ($to === $s) continue;
        $out .= '<form method="post" action="./"><input type="hidden" name="t" value="' . h($token) . '">'
            . '<input type="hidden" name="id" value="' . h($id) . '"><input type="hidden" name="to" value="' . $to . '">'
            . '<input type="hidden" name="show" value="' . h($show) . '"><button class="light" type="submit">' . $label . '</button></form>';
    }
    $out .= '</div></div>';
}
if ($shown === 0) $out .= '<p class="empty">' . ($show === 'done' ? 'Nothing marked done yet.' : 'No messages here. All caught up!') . '</p>';
$out .= '</main>';

page('Flight Tools feedback', $out);
