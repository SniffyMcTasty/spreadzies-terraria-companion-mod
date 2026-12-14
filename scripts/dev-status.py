"""Private tailnet status service. Run with a dedicated, mode-0700 working directory."""
import argparse
import base64
import datetime
import fcntl
import http.server
import ipaddress
import json
import os
import ssl
import time
from pathlib import Path

from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.x509.oid import NameOID

SIGNER = Path("signer.pem")
TLS = Path("https.pem")
CERT = Path("https.crt")
STATUS = Path("status.json")
AUDIENCE = "terraria-companion-dev-v1"


def save(path, data):
    temp = path.with_suffix(".tmp")
    with temp.open("wb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())
    temp.replace(path)


def private_key(path):
    key = ec.generate_private_key(ec.SECP256R1())
    save(path, key.private_bytes(serialization.Encoding.PEM,
                                  serialization.PrivateFormat.PKCS8,
                                  serialization.NoEncryption()))
    return key


def initialize(address):
    if any(p.exists() for p in (SIGNER, TLS, CERT, STATUS)):
        raise SystemExit("Status service already initialized")
    signing = private_key(SIGNER)
    tls = private_key(TLS)
    name = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, "Companion private status")])
    now = datetime.datetime.now(datetime.timezone.utc)
    cert = (x509.CertificateBuilder().subject_name(name).issuer_name(name)
            .public_key(tls.public_key()).serial_number(x509.random_serial_number())
            .not_valid_before(now - datetime.timedelta(minutes=1))
            .not_valid_after(now + datetime.timedelta(days=365))
            .add_extension(x509.SubjectAlternativeName([x509.IPAddress(address)]), False)
            .sign(tls, hashes.SHA256()))
    save(CERT, cert.public_bytes(serialization.Encoding.PEM))
    public = signing.public_key().public_bytes(serialization.Encoding.DER,
                                               serialization.PublicFormat.SubjectPublicKeyInfo)
    print(base64.b64encode(public).decode())
    print(cert.fingerprint(hashes.SHA256()).hex().upper())
    publish("initialize")


def publish(action):
    with open("publish.lock", "a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        signer = serialization.load_pem_private_key(SIGNER.read_bytes(), password=None)
        sequence, epoch, decision = 0, 0, "allow"
        if action != "initialize":
            prior = json.loads(STATUS.read_bytes())
            body = prior["payload"].encode("ascii")
            signer.public_key().verify(base64.b64decode(prior["signature"]), body,
                                       ec.ECDSA(hashes.SHA256()))
            audience, serial, old_epoch, issued, _, decision = body.decode().split("|")
            if audience != AUDIENCE or int(issued) > time.time():
                raise ValueError("Unexpected status history or clock rollback")
            sequence, epoch = int(serial), int(old_epoch)
        if action == "revoke":
            epoch += 1
            decision = "stop"
        elif action == "allow":
            decision = "allow"
        # Allow a small host clock difference while preserving the strict 900 s interval.
        now = int(time.time()) - 5
        payload = f"{AUDIENCE}|{sequence + 1}|{epoch}|{now}|{now + 900}|{decision}"
        signature = signer.sign(payload.encode("ascii"), ec.ECDSA(hashes.SHA256()))
        save(STATUS, json.dumps({"payload": payload, "signature": base64.b64encode(signature).decode()}).encode())


class Handler(http.server.BaseHTTPRequestHandler):
    def setup(self):
        self.request.settimeout(5)
        super().setup()

    def log_message(self, *args):
        pass

    def do_GET(self):
        if self.path != "/status.json":
            self.send_error(404)
            return
        data = STATUS.read_bytes()
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(data)


def serve(address):
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.load_cert_chain(CERT, TLS)
    with http.server.ThreadingHTTPServer((str(address), 18443), Handler) as server:
        server.socket = context.wrap_socket(server.socket, server_side=True,
                                            do_handshake_on_connect=False)
        server.serve_forever()


if __name__ == "__main__":
    os.umask(0o077)
    parser = argparse.ArgumentParser()
    parser.add_argument("action", choices=["init", "refresh", "revoke", "allow", "serve"])
    parser.add_argument("--address", type=ipaddress.IPv4Address)
    args = parser.parse_args()
    if args.action in ("init", "serve"):
        if args.address not in ipaddress.ip_network("100.64.0.0/10"):
            parser.error("Specify the private Tailscale IPv4 address")
        if args.action == "init":
            initialize(args.address)
        else:
            serve(args.address)
    else:
        publish(args.action)
