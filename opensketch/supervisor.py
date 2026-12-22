"""Keeps the hosted server answering: `python -m opensketch --supervise` runs the server as a child process,
asks it for /healthz every few seconds and restarts it when it stops answering or exits.

Why: Fly.io restarts a machine only when its process exits, and its health checks never restart anything. A
server stuck in a CAD call (or starved of CPU, or with every worker thread busy) keeps running and answers
nothing, so it would stay down until the next deploy.

Before killing a hung server the supervisor sends it SIGUSR1, which makes it print every thread's stack to
the log (faulthandler, works while another thread holds the GIL), so the log shows what it was stuck on.
"""

from __future__ import annotations

import os
import signal
import subprocess
import sys
import threading
import time
import urllib.request
from pathlib import Path

from . import persist

HANG_SECONDS = 120.0   # no answer for this long after it has answered once -> restart
DUMP_SECONDS = 30.0    # no answer for this long -> the server prints its thread stacks once (it keeps running)
BOOT_SECONDS = 180.0   # never answered this long after starting -> restart
INTERVAL = 5.0         # seconds between checks
TIMEOUT = 8.0          # seconds one check may take
STOP_WAIT = 8.0        # seconds the server gets to stop by itself before it is killed (the host's own kill timeout must be more)
MAX_FAILS = 6          # servers in a row that never answered -> the supervisor exits 1, so Fly sees a failed machine


def _log(msg: str) -> None:
    print(f"OpenSketch supervisor: {msg}", flush=True)


class Supervisor:
    def __init__(self, cmd: list[str], url: str, *, interval: float = INTERVAL, timeout: float = TIMEOUT,
                 hang: float = HANG_SECONDS, boot: float = BOOT_SECONDS, stop_wait: float = STOP_WAIT,
                 dump: float = DUMP_SECONDS, backoff_max: float = 30.0, max_fails: int = MAX_FAILS, log=_log):
        self.cmd, self.url = cmd, url
        self.interval, self.timeout, self.hang, self.boot = interval, timeout, hang, boot
        self.stop_wait, self.backoff_max, self.dump, self.max_fails = stop_wait, backoff_max, dump, max_fails
        self.log = log
        self.child: subprocess.Popen | None = None
        self.restarts = 0
        self._stop = threading.Event()

    def healthy(self) -> bool:
        try:
            with urllib.request.urlopen(self.url, timeout=self.timeout) as r:
                return r.status == 200
        except Exception:
            return False

    def stop(self) -> None:
        """Stop the server and the supervisor (Fly's stop signal, Ctrl+C). Safe to call from a signal handler."""
        self._stop.set()
        child = self.child
        if child is not None and child.poll() is None:
            try:
                child.send_signal(signal.SIGINT)  # uvicorn finishes open requests and exits
            except OSError:
                pass

    def run(self) -> int:
        fails = 0  # servers in a row that died or hung without ever answering
        while not self._stop.is_set():
            started = time.monotonic()
            # its own process group, so a restart also ends the server's CAD worker processes (cadworker.py)
            self.child = subprocess.Popen(self.cmd, start_new_session=True)
            reason, answered = self._watch(started)
            if self._stop.is_set():
                break
            # A server that crashed or was killed (out of memory) leaves its CAD workers and AI jobs behind in its
            # process group: end them before the next server starts its own, or memory runs out again.
            self._kill_group(self.child)
            fails = 0 if answered else fails + 1
            if fails:
                reason += f", {fails} in a row without an answer"
            if self.max_fails and fails >= self.max_fails:
                # a crash loop (a broken release, a bad setting): stop, so the machine shows as failed in Fly
                # (which restarts it under its own policy) instead of looking alive while serving nothing
                self.log(f"{reason}; giving up (exit code 1). The server's own output above says why.")
                self._end_child()
                return 1
            self.restarts += 1
            # a server that dies straight away (a broken deploy) is retried slower and slower, not in a tight loop
            delay = min(self.backoff_max, 2.0 ** fails) if fails else 1.0
            self.log(f"{reason}; starting it again in {delay:g} s (restart {self.restarts})")
            self._stop.wait(delay)
        self._end_child()
        return 0

    def _watch(self, started: float) -> tuple[str, bool]:
        last_ok = None
        dumped = False
        prev = time.monotonic()
        while True:
            if self._stop.wait(self.interval):
                return "stopping", last_ok is not None
            now = time.monotonic()
            if now - prev > self.interval + self.timeout + 30:
                # the whole machine was paused (Fly suspends an idle machine): time passed, but nothing hung
                self.log(f"the machine was paused for about {now - prev:.0f} s; carrying on")
                started = now if last_ok is None else started
                last_ok = now if last_ok is not None else None
            prev = now
            code = self.child.poll()
            if code is not None:
                return f"the server exited (code {code})", last_ok is not None
            ok = self.healthy()
            if self._stop.is_set():
                return "stopping", last_ok is not None
            now = time.monotonic()
            prev = now
            if ok:
                last_ok, dumped = now, False
                continue
            if last_ok is not None and now - last_ok > self.dump and not dumped and hasattr(signal, "SIGUSR1"):
                dumped = True  # leave a trace of what it is stuck on, even if it recovers by itself
                self.log(f"the server has not answered for {now - last_ok:.0f} s; its thread stacks follow")
                try:
                    self.child.send_signal(signal.SIGUSR1)
                except OSError:
                    pass
            if last_ok is None and now - started > self.boot:
                self._kill_hung()
                return f"the server did not start answering within {self.boot:g} s", False
            elif last_ok is not None and now - last_ok > self.hang:
                self._kill_hung()
                return f"the server stopped answering ({now - last_ok:.0f} s without an answer)", True

    def _kill_hung(self) -> None:
        child = self.child
        if child is None or child.poll() is not None:
            return
        if hasattr(signal, "SIGUSR1"):
            try:  # print every thread's stack to the log first
                child.send_signal(signal.SIGUSR1)
                child.wait(1.0)
            except (OSError, subprocess.TimeoutExpired):
                pass
        self._end_child(signal.SIGTERM, wait=min(self.stop_wait, 5.0))

    def _end_child(self, sig=signal.SIGINT, wait: float | None = None) -> None:
        child = self.child
        if child is None:
            return
        if child.poll() is None:
            try:
                child.send_signal(sig)
                child.wait(self.stop_wait if wait is None else wait)
            except subprocess.TimeoutExpired:
                self.log("the server did not stop by itself; killing it")
                self._kill_group(child)
                child.wait()
            except OSError:
                pass
        self._kill_group(child)  # anything it left behind (CAD worker processes)

    @staticmethod
    def _kill_group(child) -> None:
        try:
            os.killpg(child.pid, signal.SIGKILL)
        except (OSError, AttributeError):
            try:
                child.kill()
            except OSError:
                pass


def probe_url(host: str, port: int) -> str:
    """Where the supervisor asks for /healthz: 127.0.0.1 for a server on every address (0.0.0.0, or :: which
    __main__.listen_sockets also opens on IPv4), an IPv6 address in brackets, any other host as it is."""
    h = (host or "").strip().strip("[]")
    if h in ("", "0.0.0.0", "::"):
        h = "127.0.0.1"
    return f"http://[{h}]:{port}/healthz" if ":" in h else f"http://{h}:{port}/healthz"


def main(host: str, port: int) -> int:
    """Entry point for `python -m opensketch --supervise`: the server runs as a child on the same host and port.

    With OPENSKETCH_PERSIST_URL (Cloudflare Containers, whose disk does not last) the data folder is restored from
    the store first, and the server is not started when that fails (persist.py); changed state files go back to the
    store while it runs and once more after it stops."""
    syncer = None
    if persist.enabled():
        folder = Path(os.environ.get("OPENSKETCH_DATA") or Path.home() / "opensketch-data")
        try:
            sent = persist.restore(folder, allow_empty=os.environ.get("OPENSKETCH_PERSIST_EMPTY_OK") == "1", log=_log)
        except persist.StoreError as e:
            _log(f"not starting the server: {e}")
            return 2
        syncer = persist.Syncer(folder, sent=sent, log=_log)
        syncer.start()
        _log(f"copying changed state files to the data store every {syncer.every:g} s")
    cmd = [sys.executable, "-m", "opensketch", "--host", host, "--port", str(port), "--no-browser"]
    sup = Supervisor(cmd, probe_url(host, port),
                     hang=float(os.environ.get("OPENSKETCH_HANG_SECONDS", HANG_SECONDS)),
                     boot=float(os.environ.get("OPENSKETCH_BOOT_SECONDS", BOOT_SECONDS)))

    def on_signal(_sig, _frame):
        sup.stop()

    signal.signal(signal.SIGINT, on_signal)
    signal.signal(signal.SIGTERM, on_signal)
    _log(f"watching the server at {sup.url} (restart after {sup.hang:g} s without an answer)")
    code = sup.run()
    if syncer is not None:
        if syncer.flush():
            _log("the data store has the latest state")
        else:
            _log("the latest changes may not have reached the data store")
    return code
