import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { test } from 'node:test';
import ts from 'typescript';

const source = await readFile(new URL('../../Rail.WebPages/src/services/routeSchedule.ts', import.meta.url), 'utf8');
const compiled = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 } }).outputText;
const { dailyTrainJourney, dailyTrains, dailyTrainStatus, tehranDate } = await import(`data:text/javascript;base64,${Buffer.from(compiled).toString('base64')}`);

const route = { id: '1', lineId: 1, stops: ['1', '2', '3', '4'].map((stationId, sequence) => ({ stationId, sequence })) };
const local = {
  scheduleGroupId: 1, dayTypeId: 2, directionStationId: '4', isExpress: false,
  stops: ['1', '2', '4'].map((stationId, index) => ({ sequence: index + 1, stationId })),
  legs: [
    { fromSequence: 1, travelSeconds: 100, extraBeforeLocal: 5, extraBeforeExpress: 20 },
    { fromSequence: 2, travelSeconds: 50, extraBeforeLocal: 0, extraBeforeExpress: 10 },
  ],
};
const departure = { id: 1, scheduleGroupId: 1, dayTypeId: 2, serviceDate: '2026-11-11',
  departureAt: '2026-11-11T23:59:00+03:30', nextIsExpress: true };

test('builds a selected trip with express adjustments, dwell, skipped stops and midnight rollover', () => {
  const [train] = dailyTrains({ patterns: [local], trips: [departure] }, route);
  const at = Date.parse('2026-11-12T00:01:10+03:30');
  const journey = dailyTrainJourney(train, route, at);
  assert.deepEqual(journey.stops, [
    { sequence: 1, stationId: '1', arrivalAt: '2026-11-11T20:28:30.000Z', departureAt: '2026-11-11T20:29:00.000Z' },
    { sequence: 2, stationId: '2', arrivalAt: '2026-11-11T20:31:00.000Z', departureAt: '2026-11-11T20:31:30.000Z' },
    { sequence: 3, stationId: '4', arrivalAt: '2026-11-11T20:32:30.000Z', departureAt: null },
  ]);
  assert.deepEqual(journey.position, { station: '2', fromStation: null, toStation: null });
  assert.equal(tehranDate(journey.stops[2].arrivalAt), '2026-11-12');
  assert.equal(dailyTrainStatus(train, train.departure - 1), 'upcoming');
  assert.equal(dailyTrainStatus(train, train.departure), 'active');
  assert.equal(dailyTrainStatus(train, train.arrival - 1), 'active');
  assert.equal(dailyTrainStatus(train, train.arrival), 'finished');
});

test('uses the group and day together, shares offsets, and recognizes a reverse short run', () => {
  const reverse = { ...local, dayTypeId: 3, directionStationId: '1',
    stops: [{ sequence: 1, stationId: '3' }, { sequence: 2, stationId: '2' }], legs: [local.legs[0]] };
  const [outbound, another, inbound] = dailyTrains({ patterns: [local, reverse], trips: [
    departure, { ...departure, id: 2 }, { ...departure, id: 3, dayTypeId: 3, nextIsExpress: null },
  ] }, route);
  assert.equal(outbound.forward, true);
  assert.equal(inbound.forward, false);
  assert.equal(outbound.offsets, another.offsets);
  assert.equal(inbound.arrival - inbound.departure, 100_000);
});
