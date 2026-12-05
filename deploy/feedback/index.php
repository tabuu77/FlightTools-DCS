<?php
// Flight Tools feedback inbox. Put here by deploy/publish-update.sh; don't edit on the server.
//
// Takes one small JSON message from the app's Feedback tab and appends it as one line to a file OUTSIDE the website
// folder (~/dcsflighttools_feedback/feedback.jsonl), so nothing sent here can ever be served or run.
//   * POST + JSON only, 16 KB cap, fixed fields with length caps, control characters stripped.
//   * No mail, no shell, no database, no file names from the sender.
//   * Rate limits: per sender (salted hash of the address, never the address itself) and a global daily cap.
//   * The sender's address is NOT stored with the message.
declare(strict_types=1);

header_remove('X-Powered-By');
header('Content-Type: application/json; charset=utf-8');
header('Cache-Control: no-store');
header('X-Content-Type-Options: nosniff');

function answer(int $code, array $body): void
{
    http_response_code($code);
    echo json_encode($body);
    exit;
}

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') answer(405, ['ok' => false, 'error' => 'POST only']);
if (stripos($_SERVER['CONTENT_TYPE'] ?? '', 'application/json') !== 0) answer(415, ['ok' => false, 'error' => 'JSON only']);
if (($_SERVER['HTTP_X_FLIGHTTOOLS'] ?? '') !== 'feedback') answer(400, ['ok' => false, 'error' => 'Send this from Flight Tools']);

$raw = file_get_contents('php://input', false, null, 0, 16 * 1024 + 1);
if ($raw === false || strlen($raw) > 16 * 1024) answer(413, ['ok' => false, 'error' => 'Too long']);
$in = json_decode($raw, true, 4);
if (!is_array($in)) answer(400, ['ok' => false, 'error' => 'Not valid JSON']);

// Printable text only (keeps line breaks in the message), trimmed and cut to length.
function clean($v, int $max, bool $lines = false): string
{
    if (!is_string($v)) return '';
    $v = mb_convert_encoding($v, 'UTF-8', 'UTF-8');
    $v = preg_replace($lines ? '/[^\P{C}\n]/u' : '/\p{C}/u', '', $v) ?? '';
    $v = trim($v);
    return mb_substr($v, 0, $max);
}

$kind = clean($in['kind'] ?? '', 20);
if (!in_array($kind, ['Bug', 'Idea', 'Question', 'Other'], true)) $kind = 'Other';
$message = clean($in['message'] ?? '', 4000, true);
if (mb_strlen($message) < 3) answer(400, ['ok' => false, 'error' => 'Please write a message']);

$entry = [
    'id' => bin2hex(random_bytes(6)),
    'received' => gmdate('Y-m-d\TH:i:s\Z'),
    'kind' => $kind,
    'message' => $message,
    'contact' => clean($in['contact'] ?? '', 100),
    'app' => clean($in['app'] ?? '', 20),
    'aircraft' => clean($in['aircraft'] ?? '', 64),
    'windows' => clean($in['windows'] ?? '', 80),
];

$dir = require __DIR__ . '/config.php';      // written by publish-update.sh: the inbox folder outside public_html
if (!is_string($dir) || !is_dir($dir)) answer(503, ['ok' => false, 'error' => 'Inbox not set up']);

// One lock for the limits and the write, so two sends at once can't slip past a limit.
$lock = fopen($dir . '/.lock', 'c');
if ($lock === false || !flock($lock, LOCK_EX)) answer(503, ['ok' => false, 'error' => 'Busy, try again']);

$saltFile = $dir . '/.salt';
if (!is_file($saltFile)) { file_put_contents($saltFile, bin2hex(random_bytes(32))); chmod($saltFile, 0600); }
// The CF-Connecting-IP header is believed only when the request really came through Cloudflare; anyone who reaches
// the server directly could write any address there and pose as many senders.
function in_cidr(string $ip, string $cidr): bool
{
    [$net, $bits] = explode('/', $cidr);
    $a = @inet_pton($ip); $b = @inet_pton($net);
    if ($a === false || $b === false || strlen($a) !== strlen($b)) return false;
    $bits = (int)$bits; $bytes = intdiv($bits, 8); $rest = $bits % 8;
    if (substr($a, 0, $bytes) !== substr($b, 0, $bytes)) return false;
    if ($rest === 0) return true;
    $mask = chr((0xFF << (8 - $rest)) & 0xFF);
    return (($a[$bytes] & $mask) === ($b[$bytes] & $mask));
}
const CLOUDFLARE = ['173.245.48.0/20', '103.21.244.0/22', '103.22.200.0/22', '103.31.4.0/22', '141.101.64.0/18', '108.162.192.0/18',
    '190.93.240.0/20', '188.114.96.0/20', '197.234.240.0/22', '198.41.128.0/17', '162.158.0.0/15', '104.16.0.0/13', '104.24.0.0/14',
    '172.64.0.0/13', '131.0.72.0/22', '2400:cb00::/32', '2606:4700::/32', '2803:f800::/32', '2405:b500::/32', '2405:8100::/32',
    '2a06:98c0::/29', '2c0f:f248::/32'];
$peer = $_SERVER['REMOTE_ADDR'] ?? '';
$viaCloudflare = false;
foreach (CLOUDFLARE as $range) if (in_cidr($peer, $range)) { $viaCloudflare = true; break; }
$ip = ($viaCloudflare && filter_var($_SERVER['HTTP_CF_CONNECTING_IP'] ?? '', FILTER_VALIDATE_IP)) ? $_SERVER['HTTP_CF_CONNECTING_IP'] : $peer;
$who = substr(hash_hmac('sha256', $ip, (string)file_get_contents($saltFile)), 0, 16);

$rateFile = $dir . '/.rate.json';
$now = time();
$rate = is_file($rateFile) ? (json_decode((string)file_get_contents($rateFile), true) ?: []) : [];
$times = [];
foreach (($rate['who'] ?? []) as $k => $list) {
    $list = array_values(array_filter((array)$list, fn($t) => is_int($t) && $t > $now - 86400));
    if ($list) $times[$k] = $list;
}
$day = array_values(array_filter((array)($rate['all'] ?? []), fn($t) => is_int($t) && $t > $now - 86400));
$mine = $times[$who] ?? [];
$lastHour = count(array_filter($mine, fn($t) => $t > $now - 3600));
if ($lastHour >= 5 || count($mine) >= 20) answer(429, ['ok' => false, 'error' => 'That is a lot of feedback for now. Please try again later.']);
if (count($day) >= 300) answer(429, ['ok' => false, 'error' => 'The inbox is busy today. Please try again tomorrow.']);

$inbox = $dir . '/feedback.jsonl';
if (is_file($inbox) && filesize($inbox) > 5 * 1024 * 1024) answer(507, ['ok' => false, 'error' => 'The inbox is full. Please try again in a few days.']);

$line = json_encode($entry, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES | JSON_INVALID_UTF8_SUBSTITUTE) . "\n";
if (file_put_contents($inbox, $line, FILE_APPEND) === false) answer(500, ['ok' => false, 'error' => 'Could not save, try again later']);
@chmod($inbox, 0600);

$mine[] = $now; $times[$who] = $mine; $day[] = $now;
file_put_contents($rateFile, json_encode(['who' => $times, 'all' => $day]));
flock($lock, LOCK_UN);

answer(200, ['ok' => true, 'id' => $entry['id']]);
