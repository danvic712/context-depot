import test from "node:test";
import assert from "node:assert/strict";
import { observedPair, projectIdentity, signPair } from "../src/continuity.ts";

const host = {id:"1".repeat(32),secret:"2".repeat(64),project:"A".repeat(64),directory:"/local",approvalFile:"local.json"};
const turn = {turnId:"T",eventId:"E",clientSessionId:"S",messages:[
  {role:"user",content:"这个项目默认使用中文"},{role:"assistant",content:"ok"}
]} as const;
const entries = ["u","a","u2","a2"].map((id,i,ids)=>({type:"message",id,parentId:ids[i-1]??null,
  message:{role:i%2?"assistant":"user",content:"fixture"}}));

test("proof matches .NET fixture and excludes local identifiers",()=>{
  const {revision,header}=signPair(host,"pi",turn,"B".repeat(64),"-",1800000000);
  assert.equal(revision,"3DC9E8C584DB3275133954CE831B0A3B6191F31C620E9473A7AE7AF9DB568CF9");
  assert.equal(header.split(".").at(-1),"5C5CC67A44E09124DC95FF30C5D0D2D7C91923398C35CD9A269D90539B83A876");
  assert.ok(!header.includes(host.directory) && !header.includes(host.secret));
});

test("directory approvals are isolated by registered host, agent, connection and key", () => {
  const registration = { id: host.id, agent: "pi", server: "context-depot" };
  const identity = (changes: Partial<typeof registration>, key = "first") =>
    projectIdentity(host.secret, "/repo", "target", key, { ...registration, ...changes });
  assert.notEqual(identity({}), identity({}, "second"));
  assert.notEqual(identity({}), identity({ id: "3".repeat(32) }));
  assert.notEqual(identity({}), identity({ agent: "thinkrail" }));
  assert.notEqual(identity({}), identity({ server: "other" }));
});

test("only a paired direct native successor can reference the acknowledged revision",()=>{
  const prior=observedPair(host,"pi",turn,entries.slice(0,2),null)!;
  const next=observedPair(host,"pi",{...turn,turnId:"next"},entries,"a",prior.node)!;
  assert.equal(next.header.split(".")[5],prior.node.revision);
  assert.equal(next.current(entries),true);
  const edited=structuredClone(entries);
  edited[0].message.content="replacement";
  assert.equal(next.current(edited),false);
  assert.equal(observedPair(host,"pi",turn,edited,"a",prior.node)?.header.split(".")[5],"-");
  assert.equal(observedPair(host,"pi",{...turn,clientSessionId:"other"},entries,"a",prior.node)?.header.split(".")[5],"-");
  const duplicate = structuredClone(entries);
  duplicate[3].id = duplicate[0].id;
  assert.equal(observedPair(host,"pi",turn,duplicate,"a",prior.node),undefined);
  edited[2].parentId="fork";
  assert.equal(observedPair(host,"pi",turn,edited,"a",prior.node),undefined);
});

test("editing the original project breaks a third turn even when its direct parent is unchanged", () => {
  const first = observedPair(host, "pi", turn, entries.slice(0, 2), null)!;
  const second = observedPair(host, "pi", { ...turn, turnId: "second" }, entries, "a", first.node)!;
  const branch = [...structuredClone(entries), { ...entries[0], id: "u3", parentId: "a2" },
    { ...entries[1], id: "a3", parentId: "u3" }];
  const observe = () => observedPair(host, "pi", { ...turn, turnId: "third" }, branch, "a2", second.node)!;
  const third = observe();
  assert.equal(third.header.split(".")[5], second.node.revision);
  branch[0].message.content = "different project";
  assert.equal(third.current(branch), false);
  assert.equal(observe().header.split(".")[5], "-");
});
