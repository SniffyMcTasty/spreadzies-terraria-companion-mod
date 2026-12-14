import json
from pathlib import Path

from jsonschema import Draft7Validator

schema = json.loads(Path("protocol/v1.json").read_text())
Draft7Validator.check_schema(schema)
samples = json.loads(Path("artifacts/samples.json").read_text())
assert samples.keys() == schema["definitions"].keys()
for name, shape in schema["definitions"].items():
    Draft7Validator(shape).validate(samples[name])
print("All response shapes match protocol v1")
