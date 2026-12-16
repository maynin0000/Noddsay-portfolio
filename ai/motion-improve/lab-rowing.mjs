// 노 젓기 재학습용 실험실(ideas-room-lab) 도구. 실험실 코드(learn.mjs · session.mjs)를 그대로 불러 쓴다(Node 18 이상).
//
//   node ai/motion-improve/lab-rowing.mjs export-legacy --lab C:/…/ideas-room-lab --out Logs/motion-improve/rowing-legacy.json
//     지금 노 젓기 모델(rowing-model.json)을 만든 9명 녹화(ideas-room-lab/rowing-data/사람/*.json, 밑줄 폴더 빼고)의 학습 견본을
//     train-model.mjs와 같은 순서 · 같은 특징(learn.mjs windowsOf · samplesOf)으로 내보낸다. 파이썬 재학습(rowing_forest.py)이 이것을 읽는다.
//     녹화 원본(관절)은 내보내지 않고 창 특징 40개 · 라벨 · 사람 · 녹화 동작만 쓴다. --check-model 파일을 주면 같은 견본으로 JS 학습 결과도 쓴다.
//
//   node ai/motion-improve/lab-rowing.mjs fake-tutorial --lab C:/…/ideas-room-lab --out <폴더> [--people 3]
//     시험용 가짜 튜토리얼 카메라 로그: 녹화(전진 · 후진)를 카메라 로그 형식(P · J 줄)으로 바꾸고 녹화마다 RREQ · RREQEND 줄을 붙인다.
//     사람 하나 = 경기 하나 = 날짜 하나(2026-12-01부터). 파이프라인 배관 시험용이지 성능 숫자용이 아니다(같은 녹화가 학습 견본에도 들어 있음).
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const argv = process.argv.slice(2);
const cmd = argv[0];
const opt = {};
for (let i = 1; i < argv.length; i++) if (argv[i].startsWith('--')) opt[argv[i].slice(2)] = argv[i + 1] && !argv[i + 1].startsWith('--') ? argv[++i] : true;
if (!['export-legacy', 'fake-tutorial'].includes(cmd) || !opt.lab || !opt.out) {
  console.error('사용: node lab-rowing.mjs export-legacy|fake-tutorial --lab <ideas-room-lab 폴더> --out <파일 또는 폴더>');
  process.exit(2);
}
const REC = path.join(path.resolve(opt.lab), 'outputs', 'rowing-recorder'), DATA = path.join(path.resolve(opt.lab), 'rowing-data');
const learn = await import(pathToFileURL(path.join(REC, 'learn.mjs')).href);
const session = await import(pathToFileURL(path.join(REC, 'session.mjs')).href);

// train-model.mjs와 같은 순서로 녹화를 읽는다(사람 폴더 · 파일 이름 readdir 순)
function loadRecordings(keepFrames) {
  const all = [];
  for (const person of fs.readdirSync(DATA).filter(p => !p.startsWith('_') && fs.statSync(path.join(DATA, p)).isDirectory())) {
    for (const f of fs.readdirSync(path.join(DATA, person)).filter(n => n.endsWith('.json'))) {
      const d = JSON.parse(fs.readFileSync(path.join(DATA, person, f), 'utf8'));
      if (!Array.isArray(d.frames)) continue;
      const expanded = d.frames.map(fr => ({ t: fr.t, ...session.expandFrame(fr) }));
      const frames = expanded.map(fr => ({ t: fr.t, f: fr.lm ? learn.frameFeatures(fr.lm, fr.world) : { ok: false } }));
      all.push({ person: d.person, condition: d.condition, file: f, wins: keepFrames ? null : learn.windowsOf(frames), raw: keepFrames ? expanded : null });
    }
  }
  return all;
}

if (cmd === 'export-legacy') {
  const all = loadRecordings(false);
  const dir = learn.dirRecs(all), cmdR = learn.cmdRecs(all);
  // learn.mjs samplesOf와 같은 순서 · 라벨(젓기 · 안 함 녹화는 창마다, 명령 동작 녹화는 CMD_EVERY 창마다 하나를 안 함으로)
  const samples = [
    ...dir.flatMap(r => r.wins.map(w => ({ x: w.x, y: session.byId[r.condition].dir, person: r.person, condition: r.condition }))),
    ...cmdR.flatMap(r => r.wins.filter((_, i) => i % learn.CMD_EVERY === 0).map(w => ({ x: w.x, y: 'none', person: r.person, condition: r.condition }))),
  ];
  const check = learn.samplesOf(all);
  if (check.length !== samples.length || check.some((s, i) => s.y !== samples[i].y || s.x !== samples[i].x)) throw new Error('samplesOf와 순서가 달라요');
  const out = {
    app: 'noddsay motion-improve rowing-legacy', createdAt: new Date().toISOString(), lab: path.resolve(opt.lab),
    people: [...new Set(dir.map(r => r.person))].length, recordings: dir.length, commandRecordings: cmdR.length, cmdEvery: learn.CMD_EVERY,
    featureNames: learn.FEATURE_NAMES, samples,
  };
  fs.mkdirSync(path.dirname(path.resolve(opt.out)), { recursive: true });
  fs.writeFileSync(opt.out, JSON.stringify(out));
  console.log(`기존 견본 ${samples.length}개(사람 ${out.people}명 · 젓기 · 안 함 녹화 ${out.recordings}개 + 명령 동작 ${out.commandRecordings}개) → ${opt.out}`);
  if (opt['check-model']) {
    const model = learn.trainDir(check);
    for (const t of model.trees) { t.th = t.th.map(v => +v.toPrecision(6)); t.p = t.p.map(a => a && a.map(v => Math.round(v * 1e4) / 1e4)); }
    fs.writeFileSync(opt['check-model'], JSON.stringify(model));
    console.log(`JS 학습 결과(같은 견본) → ${opt['check-model']}`);
  }
}

if (cmd === 'fake-tutorial') {
  // 카메라 로그 J 줄(CameraLogFormat): 2D 15개(영상 비율 × 10000, 보임 × 1000) + 3D 10개(mm)
  const POINTS = [0, 2, 5, 11, 12, 13, 14, 15, 16, 19, 20, 23, 24, 25, 26], WORLD = [11, 12, 13, 14, 15, 16, 23, 24, 25, 26];
  const people = Number(opt.people || 3);
  const all = loadRecordings(true).filter(r => ['fwd', 'back'].includes(session.byId[r.condition]?.dir));
  const names = [...new Set(all.map(r => r.person))].slice(0, people);
  fs.mkdirSync(opt.out, { recursive: true });
  const s3 = v => (v / 1000).toFixed(3);
  names.forEach((person, n) => {
    const day = `2026-12-${String(n + 1).padStart(2, '0')}`;
    const lines = [`#meta ${JSON.stringify({ schema: 1, eventId: `f${String(n + 1).padStart(7, "0")}-fake-tutorial`, clientVersion: 'fake', mapId: 'Tutorial', startedAt: `${day}T10:00:00+09:00`, fake: true })}`, 't,kind'];
    let T = 1000, count = 0;
    for (const r of all.filter(x => x.person === person)) {
      const frames = r.raw.filter(f => f.t != null);
      if (frames.length < 30) continue;
      const t0 = frames[0].t, dur = frames[frames.length - 1].t - t0;
      const dir = session.byId[r.condition].dir === 'fwd' ? 'Forward' : 'Backward';
      lines.push(`${s3(T)},RREQ,1,${dir},${Math.round(dur + 1000)}`);
      for (const f of frames) {
        const t = T + (f.t - t0);
        lines.push(`${s3(t)},P,0.56250,0.0`);
        if (!f.lm) continue;
        const j = [];
        for (const k of POINTS) { const p = f.lm[k]; j.push(Math.round(p.x * 10000), Math.round(p.y * 10000), Math.round((p.visibility ?? 0) * 1000)); }
        for (const k of WORLD) { const w = f.world ? f.world[k] : { x: 0, y: 0, z: 0 }; j.push(Math.round(w.x * 1000), Math.round(w.y * 1000), Math.round(w.z * 1000)); }
        lines.push(`${s3(t)},J,1,${j.join(',')}`);
      }
      lines.push(`${s3(T + dur)},RREQEND,1,${dir},done`);
      for (let g = 100; g <= 2000; g += 100) lines.push(`${s3(T + dur + g)},P,0.56250,0.0`); // 지시 사이 2초: 사람 없음
      T += dur + 2100;
      count++;
    }
    const file = path.join(opt.out, `fake-tutorial-${n + 1}.csv`);
    fs.writeFileSync(file, lines.join('\n') + '\n');
    console.log(`${file}: ${person} · 지시 ${count}개 · ${(T / 1000).toFixed(0)}초 · ${day}`);
  });
}
