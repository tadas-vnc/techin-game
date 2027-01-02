"""Serves the web version of the game (Builds/Web).

python Tools/serve_web.py          only this computer can open it
python Tools/serve_web.py --lan    so can the other computers on the same network
"""
import http.server
import os
import socket
import sys
import webbrowser

LAN = "--lan" in sys.argv
FOLDER = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Builds", "Web")
PORTS = range(8765, 8775)


class Game(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=FOLDER, **kwargs)

    def end_headers(self):
        path = self.path.split("?")[0]
        if path.endswith(".unityweb"):
            self.send_header("Content-Encoding", "gzip")  # (the browser unpacks it itself, which is quicker)
        self.send_header("Cache-Control", "no-cache")  # a new build shows up at once
        super().end_headers()

    def guess_type(self, path):
        if path.endswith(".wasm.unityweb"):
            return "application/wasm"
        if path.endswith(".js.unityweb"):
            return "application/javascript"
        return super().guess_type(path)

    def list_directory(self, path):
        self.send_error(404)

    def log_message(self, *args):
        pass


class Server(http.server.ThreadingHTTPServer):
    allow_reuse_address = False
    daemon_threads = True

    def server_bind(self):
        if hasattr(socket, "SO_EXCLUSIVEADDRUSE"):  # (Windows would let two programs share a port)
            self.socket.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
        super().server_bind()

    def handle_error(self, request, client_address):
        pass  # a browser that closed the page half way


def network_address():
    """This computer's address on the home network. With a VPN on, the usual way out is the VPN's own address, which
    nobody else can reach: an ordinary home address (192.168...) is taken first."""
    found = set()
    try:
        found.update(info[4][0] for info in socket.getaddrinfo(socket.gethostname(), None, socket.AF_INET))
    except OSError:
        pass
    way_out = None
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
        try:
            s.connect(("192.0.2.1", 9))  # (nothing is sent)
            way_out = s.getsockname()[0]
            found.add(way_out)
        except OSError:
            pass
    found = [a for a in found if not a.startswith(("127.", "169.254."))]
    found.sort(key=lambda a: (not a.startswith("192.168."), a != way_out, a))
    return found[0] if found else None


def main():
    if not os.path.exists(os.path.join(FOLDER, "index.html")):
        sys.exit("There's no web build yet. In Unity: Stolen Star > Build for Web.")
    for port in PORTS:
        try:
            server = Server(("0.0.0.0" if LAN else "127.0.0.1", port), Game)
            break
        except OSError:
            continue
    else:
        sys.exit("Ports 8765 to 8774 are all in use.")
    print("\n  THE STOLEN STAR\n")
    print(f"  On this computer:     http://localhost:{port}")
    if LAN:
        address = network_address()
        if address:
            print(f"  On the same network:  http://{address}:{port}")
            print("\n  If Windows asks whether Python may use the network, allow it.")
        else:
            print("  This computer isn't on a network right now.")
    print("\n  Keep this window open while anyone is playing. Close it to stop.\n", flush=True)
    if "--quiet" not in sys.argv:
        webbrowser.open(f"http://localhost:{port}")
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass


main()
