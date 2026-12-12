import assert from 'node:assert/strict';
import {makeState,gain,die,revive,recover,craft} from '../core.mjs';
const s=makeState();assert(gain(s,'Swordsmanship'));s.skills.Swordsmanship=1000;assert(!gain(s,'Swordsmanship'));s.locks.Magery='hold';assert(!gain(s,'Magery'));s.gold=12;assert(die(s,10,10));assert(!recover(s,10,10));assert(revive(s));assert(recover(s,10,10));assert.equal(s.gold,12);s.bag.ingot=3;assert(craft(s));assert.equal(s.weapon,12);console.log('core smoke tests passed');
