"""Optional test fixture regeneration. Needs Python and zstandard, not a build dependency."""
from pathlib import Path
import base64
import zstandard

def frame(body):
    return base64.b64encode(zstandard.ZstdCompressor().compress(body)).decode("ascii")

sample = (b'{"timestamp":"2026-03-19T13:02:05Z","ordinal":7,"type":"event_msg",'
          b'"payload":{"type":"token_count","info":{"last_token_usage":{"total_tokens":47},'
          b'"model_context_window":100}}}\n')
out = Path(__file__).resolve().parents[1] / "tests" / "Frames.cs"
out.write_text("// Synthetic data only. See scripts/fixtures.py\nstatic class Frames {\n"
               '    public const string Long = "' + frame((b"x"*1023 + b"\n")*4280 + sample) + '";\n'
               '    public const string Short = "' + frame(sample.replace(b"47",b"58")) + '";\n}\n', encoding="utf-8")
