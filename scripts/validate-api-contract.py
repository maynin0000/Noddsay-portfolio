"""Validate the local four-player contract and its synthetic examples; never call an API server."""

from copy import deepcopy
from datetime import datetime, timedelta, timezone
from pathlib import Path
import json
import re

import yaml
from jsonschema.exceptions import ValidationError
from openapi_schema_validator import OAS30Validator, OAS30WriteValidator
from openapi_spec_validator import validate
from referencing import Registry, Resource
from referencing.jsonschema import DRAFT4


ROOT = Path(__file__).resolve().parents[1]
SPEC = yaml.safe_load((ROOT / "docs/api/openapi.yaml").read_text(encoding="utf-8"))
URI = "urn:noddsay:api"
REGISTRY = Registry().with_resource(
    URI, Resource.from_contents(SPEC, default_specification=DRAFT4)
)
METHODS = {"get", "post", "put", "delete", "patch", "options", "head", "trace"}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def walk(value, path=()):
    if isinstance(value, dict):
        yield path, value
        for key, child in value.items():
            yield from walk(child, (*path, str(key)))
    elif isinstance(value, list):
        for index, child in enumerate(value):
            yield from walk(child, (*path, str(index)))


def pointer(path):
    return "/" + "/".join(part.replace("~", "~0").replace("/", "~1") for part in path)


def resolve(reference):
    require(reference.startswith("#/"), f"Unexpected external reference: {reference}")
    value = SPEC
    for part in reference[2:].split("/"):
        part = part.replace("~1", "/").replace("~0", "~")
        value = value[int(part)] if isinstance(value, list) else value[part]
    return value


def validator(path, validator_type=OAS30Validator):
    return validator_type(
        {"$ref": URI + "#" + pointer(path)},
        registry=REGISTRY,
        format_checker=OAS30Validator.FORMAT_CHECKER,
    )


def check_examples():
    count = 0
    for path, node in walk(SPEC):
        if "$ref" in node:
            resolve(node["$ref"])
        if "discriminator" in node:
            for target in node["discriminator"].get("mapping", {}).values():
                resolve(target)
        schema_path = (*path, "schema") if "schema" in node else path
        if "example" in node and ("schema" in node or "type" in node or "$ref" in node):
            validator(schema_path).validate(node["example"])
            count += 1
        if "schema" in node and "examples" in node:
            for example in node["examples"].values():
                validator(schema_path).validate(example["value"])
                count += 1
    for name, schema in SPEC.get("x-local-events", {}).items():
        require(resolve(schema["$ref"]).get("example") is not None, f"No example: {name}")
    return count


def operations():
    return {
        operation["operationId"]: (path, method, operation)
        for path, item in SPEC["paths"].items()
        for method, operation in item.items()
        if method in METHODS
    }


def example(operation_id, status=None, name=None):
    operation = operations()[operation_id][2]
    container = operation["requestBody"] if status is None else operation["responses"][str(status)]
    media = container["content"]["application/json"]
    return media["examples"][name]["value"] if name else media["example"]


def check_surface():
    ops = operations()
    actual = {(method.upper(), path) for path, method, _ in ops.values()}
    markdown = (ROOT / "docs/api/local4-api-contract.md").read_text(encoding="utf-8")
    documented = set(re.findall(r"`(GET|POST|PUT|DELETE|PATCH) (/[^`]+)`", markdown))
    require(actual == documented, f"HTTP table mismatch: {actual ^ documented}")
    for _, _, operation in ops.values():
        for code, response in operation["responses"].items():
            response = resolve(response["$ref"]) if "$ref" in response else response
            require("X-Request-Id" in response.get("headers", {}), "Missing request ID")
            if code == "204":
                require("content" not in response, "204 must not have a body")
    require(len(ops) == 54, "Expected 54 active operations")
    require(len(ops) == sum(method in METHODS for item in SPEC["paths"].values() for method in item), "Duplicate operation IDs")
    for path, method, operation in ops.values():
        require(not path.startswith(("/rooms", "/races", "/leaderboards")) and "/versions/" not in path, "Retired path exposed")
        if path.startswith(("/maps", "/characters", "/items", "/motions", "/users/me")):
            require(operation.get("security", SPEC["security"]) == [{"BearerAuth": []}], "Missing account authorization")
    require(ops["submitProgressEvent"][:2] == ("/users/me/progress-events/{eventId}", "put"), "Unstable replay identity")
    return len(ops)


def check_rejected_inputs():
    body = example("submitProgressEvent")
    cases = [
        ("ProgressEvent", dict(body, userId="forged-owner")),
        ("ProgressEvent", dict(body, photoBase64="not-allowed")),
        ("ProgressEvent", dict(body, completed="true")),
        ("ProgressEvent", dict(body, itemUses=[{"itemId":"example", "count":0}])),
        ("ProgressEvent", dict(body, itemCounters=[{"itemId":"example", "count":1001}])),
        ("ProgressEvent", dict(body, itemUses=[{"itemId":str(i), "count":1} for i in range(101)])),
        ("ProgressEvent", {k:v for k,v in body.items() if k != "completed"}),
        ("RegisterRequest", {k:v for k,v in example("registerUser").items() if k != "signupToken"}),
        ("RegisterRequest", dict(example("registerUser"), signupToken="gr_"+"x"*43)),
        ("RegisterRequest", {"email":"valid@example.com", "password":"Example_password_123!", "signupToken":"su_"+"x"*43}),
        ("RegisterRequest", {"email":"valid@example.com", "password":"Example_password_123!", "displayName":"x", "signupToken":"su_"+"x"*43}),
        ("RegisterRequest", {"email":"valid@example.com", "password":"short", "displayName":"valid", "signupToken":"su_"+"x"*43}),
        ("GoogleRegisterRequest", {"registrationToken":"gr_"+"x"*43}),
        ("User", dict(example("registerUser",201), teamId="forged-team")),
        ("DesktopBindRequest", {"codeChallenge":"too-short"}),
        ("DesktopExchangeRequest", {"codeVerifier":"a" * 43, "userId":"forged-owner"}),
        ("PasswordResetProof", {"verificationToken":"su_"+"x"*43, "expiresAt":"2026-11-05T00:05:00Z"}),
    ]
    for schema, value in cases:
        try:
            validator(("components", "schemas", schema), OAS30WriteValidator if schema.endswith("Request") else OAS30Validator).validate(value)
        except ValidationError:
            continue
        raise ValueError(f"Invalid input accepted by schema {schema}: {value}")
    return len(cases)


def check_flow():
    user = example("registerUser", 201)
    require(user == example("login", 200)["user"], "Login account mismatch")
    require("teamId" not in user and "displayName" in user, "Legacy account response")
    course = example("getCurrentMap",200)
    require(course == example("listMaps",200)["maps"][0], "Map list/detail mismatch")
    progress = example("submitProgressEvent")
    for key in ("mapId", "mapVersion", "rulesVersion"):
        require(progress[key] == course[key], "Progress version mismatch")
    points = course["checkpoints"]
    codes = {point["checkpointCode"] for point in points}
    require([point["sequence"] for point in points] == sorted(point["sequence"] for point in points), "Checkpoint order mismatch")
    require(all(set(point["nextCheckpointCodes"]) <= codes for point in points), "Dangling checkpoint edge")
    motion_ids = {motion["motionId"] for motion in example("listMotions",200)["motions"]}
    items = example("listItems",200)["items"]
    require(all(rule["motionId"] in motion_ids for item in items for rule in item["motionRules"]), "Dangling motion rule")
    item_ids = {item["itemId"] for item in items}
    require(all(value["itemId"] in item_ids for value in progress["itemUses"]+progress["itemCounters"]), "Unknown progress item")
    receipt = example("submitProgressEvent",200)
    require(receipt["eventId"] == operations()["submitProgressEvent"][2]["parameters"][0]["example"], "Receipt identity mismatch")
    for achievement in receipt["achievements"]:
        require(0 <= achievement["progressValue"] <= achievement["targetValue"], "Progress outside target")
        require(achievement["achievedAt"] is not None if achievement["progressValue"] == achievement["targetValue"] else achievement["achievedAt"] is None, "Achievement status mismatch")


def check_camera_contract():
    fixture = json.loads((ROOT / "backend/src/test/resources/camera-summary-v1.json").read_text(encoding="utf-8"))
    schema_path = ("components", "schemas", "CameraLogSummary")
    require(fixture == SPEC["components"]["schemas"]["CameraLogSummary"]["example"], "Camera HTTP fixture / OpenAPI sample drift")
    validator(schema_path).validate(fixture)
    extended = deepcopy(fixture)
    extended["futureMetric"] = {"sampleCount": 42}
    validator(schema_path).validate(extended)
    for race_id in (None, "28800000-0000-4000-8000-000000000001"):
        for reason in ("completed", "aborted"):
            tutorial = dict(fixture, mapId="Tutorial", mapVersion="local", rulesVersion="local", requests=[], raceEventId=race_id, endReason=reason)
            validator(schema_path).validate(tutorial)
    cases = []
    wrong_version = deepcopy(fixture); wrong_version["schema"] = 2; cases.append(wrong_version)
    missing_seat = deepcopy(fixture); missing_seat["seats"].pop(); cases.append(missing_seat)
    invalid_smile = deepcopy(fixture); invalid_smile["highlight"]["teams"][0]["peakSmileScore"] = 2.1; cases.append(invalid_smile)
    negative_timeout = deepcopy(fixture); negative_timeout["requests"][0]["timedOut"] = -1; cases.append(negative_timeout)
    for case in cases:
        try:
            validator(schema_path).validate(case)
        except ValidationError:
            continue
        raise ValueError("Invalid camera summary accepted by OpenAPI")
    operation = operations()["submitCameraLog"][2]
    require("multipart/form-data" in operation["requestBody"]["content"], "Camera upload must be multipart")
    require(set(operation["responses"]) >= {"200", "201", "400", "401", "409", "410", "413", "429", "503"}, "Camera retry/error contract incomplete")


def check_motion_contract():
    ops = operations()
    page = json.loads((ROOT / "backend/src/test/resources/motion-candidate-web-page.json").read_text(encoding="utf-8"))
    upload = json.loads((ROOT / "backend/src/test/resources/motion-candidate-upload.json").read_text(encoding="utf-8"))
    validator(("components", "schemas", "MotionWebCandidatePage")).validate(page)
    validator(("components", "schemas", "MotionCandidateUpload")).validate(upload)
    require(page == example("listDeveloperMotionCandidates", 200), "Web fixture / OpenAPI response drift")
    for field in ("metrics", "rules", "missedRequests"):
        invalid_page = deepcopy(page)
        del invalid_page["items"][0]["review"][field]
        try:
            validator(("components", "schemas", "MotionWebCandidatePage")).validate(invalid_page)
        except ValidationError:
            continue
        raise ValueError("Missing web review field accepted: " + field)
    for name in ("putMotionCandidate", "listPcMotionCandidates", "claimMotionCandidateMr", "recordMotionCandidateMr"):
        require(ops[name][2]["security"] == [{"MotionPcToken": []}], "Missing machine authentication")
    for name in ("listDeveloperMotionCandidates", "decideMotionCandidate"):
        require(ops[name][2]["security"] == [{"WebSessionCookie": []}], "Missing developer session")
    decision = ops["decideMotionCandidate"][2]
    require(any(p["name"] == "X-CSRF-Token" and p.get("required") for p in decision["parameters"]), "Missing decision CSRF")
    for schema, field in (("MotionCandidateUpload", "expectedRevision"), ("MotionCandidateDecision", "expectedRevision"), ("MotionMrClaim", "claimId"), ("MotionMrRecord", "claimId")):
        require(field in SPEC["components"]["schemas"][schema]["required"], "Missing optimistic revision or MR claim")
    body = deepcopy(SPEC["components"]["schemas"]["MotionCandidateUpload"]["example"])
    body.update(kind="rowingModel", changes={"rowingModel":"models/candidate.json"}, current={"rowingModelSha":"a" * 64})
    validator(("components", "schemas", "MotionCandidateUpload")).validate(body)
    for schema in ("MotionCandidateUpload", "MotionCandidateDecision", "MotionMrClaim", "MotionMrRecord"):
        invalid = deepcopy(SPEC["components"]["schemas"][schema]["example"])
        del invalid[SPEC["components"]["schemas"][schema]["required"][-1]]
        try:
            validator(("components", "schemas", schema)).validate(invalid)
        except ValidationError:
            continue
        raise ValueError("Missing required motion candidate field accepted")


def check_links():
    count = 0
    for relative in ("README.md", "docs/README.md", "docs/api/local4-api-contract.md", "docs/api/camera-logs.md", "docs/planning/mvp-scope.md"):
        path = ROOT / relative
        for target in re.findall(r"\[[^\]]+\]\(([^)]+)\)", path.read_text(encoding="utf-8")):
            if "://" in target or target.startswith("#"):
                continue
            require((path.parent / target.split("#")[0]).is_file(), f"Broken link in {relative}: {target}")
            count += 1
    return count


if __name__ == "__main__":
    examples = check_examples()
    validate(SPEC)
    operation_count = check_surface()
    negative_count = check_rejected_inputs()
    check_flow()
    check_camera_contract()
    check_motion_contract()
    links = check_links()
    print(f"PASS: OpenAPI 3.0.3; {operation_count} operations; {examples} examples; {negative_count} rejected inputs; sample flow; {links} local links.")
    print("Contract validation only: no server, Unity build, or physical gameplay tested.")
