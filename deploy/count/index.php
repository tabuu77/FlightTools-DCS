<?php
// Flight Tools download counter. Put here by deploy/publish-update.sh; don't edit on the server.
//
// Every installer download (the full Setup from the download page, and the small Update the app fetches) is sent
// here by updates/.htaccess. This adds one line to a tally OUTSIDE the website folder, then hands over the file.
//   * Only our own installer names in the beta or stable lane; anything else is refused.
//   * The address and User-Agent are never stored: only a salted, shortened hash of the address (the salt never
//     leaves the server), the time, and a rough type (app, browser, bot or other). So
//     different computers can be counted without keeping who they are.
//   * The installer is sent unchanged; the app still checks its SHA-256 against the signed list.
//   * no-store, so Cloudflare passes every download through instead of serving its own copy (which would go uncounted).
declare(strict_types=1);

header_remove('X-Powered-By');
header('X-Content-Type-Options: nosniff');

function refuse(int $code): void { http_response_code($code); header('Cache-Control: no-store'); exit; }

$method = $_SERVER['REQUEST_METHOD'] ?? '';
if ($method !== 'GET' && $method !== 'HEAD') refuse(405);

$lane = $_GET['lane'] ?? '';
$file = $_GET['file'] ?? '';
if (!is_string($lane) || !in_array($lane, ['beta', 'stable'], true)) refuse(404);
if (!is_string($file) || !preg_match('/^FlightTools-(Setup|Update)-[0-9]+(\.[0-9]+){1,3}\.exe$/', $file, $m)) refuse(404);

$cfg = @include __DIR__ . '/config.php';
if (!is_array($cfg) || !is_dir($cfg['updates'] ?? '') || !is_dir($cfg['stats'] ?? '')) refuse(503);
$path = $cfg['updates'] . '/' . $lane . '/' . $file;
if (!is_file($path)) refuse(404);

if ($method === 'GET') {
    // The CF-Connecting-IP header is believed only when the request really came through Cloudflare.
    $cloudflare = ['173.245.48.0/20', '103.21.244.0/22', '103.22.200.0/22', '103.31.4.0/22', '141.101.64.0/18', '108.162.192.0/18',
        '190.93.240.0/20', '188.114.96.0/20', '197.234.240.0/22', '198.41.128.0/17', '162.158.0.0/15', '104.16.0.0/13', '104.24.0.0/14',
        '172.64.0.0/13', '131.0.72.0/22', '2400:cb00::/32', '2606:4700::/32', '2803:f800::/32', '2405:b500::/32', '2405:8100::/32',
        '2a06:98c0::/29', '2c0f:f248::/32'];
    $inCidr = function (string $ip, string $cidr): bool {
        [$net, $bits] = explode('/', $cidr);
        $a = @inet_pton($ip); $b = @inet_pton($net);
        if ($a === false || $b === false || strlen($a) !== strlen($b)) return false;
        $bits = (int)$bits; $bytes = intdiv($bits, 8); $rest = $bits % 8;
        if (substr($a, 0, $bytes) !== substr($b, 0, $bytes)) return false;
        if ($rest === 0) return true;
        $mask = chr((0xFF << (8 - $rest)) & 0xFF);
        return (($a[$bytes] & $mask) === ($b[$bytes] & $mask));
    };
    $peer = (string)($_SERVER['REMOTE_ADDR'] ?? '');
    $via = false;
    foreach ($cloudflare as $r) if ($inCidr($peer, $r)) { $via = true; break; }
    $ip = ($via && filter_var($_SERVER['HTTP_CF_CONNECTING_IP'] ?? '', FILTER_VALIDATE_IP)) ? $_SERVER['HTTP_CF_CONNECTING_IP'] : $peer;

    // Counting must never stop a download: any problem here is ignored.
    try {
        $dir = $cfg['stats'];
        $saltFile = $dir . '/.salt';
        if (!is_file($saltFile)) { file_put_contents($saltFile, bin2hex(random_bytes(32)), LOCK_EX); chmod($saltFile, 0600); }
        $who = substr(hash_hmac('sha256', $ip, (string)file_get_contents($saltFile)), 0, 16);
        // One line: day, kind, lane, version, hashed sender, time (UTC), and a rough sender type
        // (app, browser, bot or other) taken from the User-Agent. Never the address or the User-Agent itself.
        $version = substr($file, strlen('FlightTools-' . $m[1] . '-'), -4);
        $ua = strtolower((string)($_SERVER['HTTP_USER_AGENT'] ?? ''));
        if (str_starts_with($ua, 'flighttools')) $agent = 'app';
        elseif ($ua === '' || preg_match('/bot|crawl|spider|slurp|preview|scan|monitor|headless|curl|wget|python|go-http|java|libwww|httpclient|okhttp|axios|node-fetch|powershell/', $ua)) $agent = 'bot';
        elseif (preg_match('/mozilla\/5\.0/', $ua)) $agent = 'browser';
        else $agent = 'other';
        $line = gmdate('Y-m-d') . ' ' . strtolower($m[1]) . ' ' . $lane . ' ' . $version . ' ' . $who . ' ' . gmdate('H:i') . ' ' . $agent . "\n";
        file_put_contents($dir . '/downloads.log', $line, FILE_APPEND | LOCK_EX);
    } catch (Throwable $e) { }
}

header('Content-Type: application/octet-stream');
header('Content-Disposition: attachment; filename="' . $file . '"');
header('Content-Length: ' . filesize($path));
header('Cache-Control: no-store');
if ($method === 'HEAD') exit;
@set_time_limit(0);
while (ob_get_level() > 0) ob_end_clean();
readfile($path);
