"""Test listener for the Flight Tools DCS export script.

Run it before starting a DCS flight:
    py -I tools\\listen.py

It listens on 127.0.0.1 only, prints a live summary plus any weapons
released, gun rounds fired and touchdowns, and saves every raw packet to
tools\\capture-<time>.jsonl so we can check the numbers afterwards.
"""

import json
import pathlib
import socket
import time

HOST, PORT = "127.0.0.1", 47820


def counts(pay):
    if not pay:
        return {}, None
    stations = {i: st.get("c", 0) for i, st in enumerate(pay.get("st") or [], 1)}
    return stations, pay.get("gun")


def main():
    out = pathlib.Path(__file__).with_name(f"capture-{time.strftime('%Y%m%d-%H%M%S')}.jsonl")
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.bind((HOST, PORT))
    print(f"Listening on {HOST}:{PORT}, saving to {out.name}. Ctrl+C to stop.")

    prev_st, prev_gun, prev_gear_down, prev_agl, last_print = None, None, None, None, 0.0
    min_vs = 0.0
    with out.open("w", encoding="utf-8") as f:
        while True:
            data, _ = sock.recvfrom(65535)
            f.write(data.decode("utf-8", "replace") + "\n")
            try:
                msg = json.loads(data)
            except ValueError:
                print("bad packet")
                continue

            kind = msg.get("k")
            if kind in ("start", "stop"):
                print(f"--- {kind} --- {msg}")
                prev_st = prev_gun = None
                continue
            if kind != "tel":
                continue

            st, gun = counts(msg.get("pay"))
            if prev_st is not None:
                for i, c in st.items():
                    if c < prev_st.get(i, c):
                        print(f"[{msg['t']:.1f}s] RELEASE station {i}: {prev_st[i]} -> {c}")
            if prev_gun is not None and gun is not None and gun < prev_gun:
                print(f"[{msg['t']:.1f}s] GUN {prev_gun - gun} rounds ({gun} left)")
            prev_st, prev_gun = st, gun

            agl = msg.get("agl")
            vs = msg.get("vs") or 0.0
            if agl is not None and agl < 15:
                min_vs = min(min_vs, vs)
            if prev_agl is not None and agl is not None and prev_agl > 1.0 >= agl:
                print(f"[{msg['t']:.1f}s] TOUCHDOWN? sink {min_vs:.2f} m/s, G {msg.get('gy')}")
                min_vs = 0.0
            prev_agl = agl

            if time.monotonic() - last_print > 2:
                last_print = time.monotonic()
                print(f"{msg.get('ac')}  IAS {msg.get('ias')}  AGL {agl}  VS {vs}  G {msg.get('gy')}  gear {msg.get('gear')}  gun {gun}")


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        pass
