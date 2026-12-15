import { CanvasError, createCanvas, joinSession } from '@github/copilot-sdk/extension';
import declaration from './extension.json' with { type: 'json' };
import { FixSrdbTestsApp } from './fix-srdb-tests-app.mjs';

const app = new FixSrdbTestsApp();

const actionHandlers = {
	analyze_test: async ({ instanceId, input }) => {
		return await app.analyzeTest(instanceId, input);
	},
	run_fix: async ({ instanceId, input }) => {
		return await app.runFix(instanceId, input);
	}
};

const session = await joinSession({
	canvases: declaration.canvases.map(canvas => createCanvas({
		...canvas,
		...(canvas.actions ? { actions: canvas.actions.map(action => ({ ...action, handler: actionHandlers[action.name] })) } : {}),
		open: async ({ instanceId, input }) => {
			return await app.open(instanceId, input, session);
		},
		onClose: async ({ instanceId }) => {
			await app.close(instanceId);
		},
	})),
});
