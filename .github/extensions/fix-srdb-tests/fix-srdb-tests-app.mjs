import http from 'http';
import { fileURLToPath } from 'url';
import path from 'path';
import os from 'os';
import fs from 'fs/promises';
import { CanvasError } from '@github/copilot-sdk/extension';

const __dirname = path.dirname(fileURLToPath(import.meta.url));

export class FixSrdbTestsApp {
	constructor() {
		this.servers = new Map();
		this.appStates = new Map();
	}

	async open(instanceId, input, session) {
		const port = await this.findAvailablePort();
		const server = http.createServer((req, res) => this.handleRequest(req, res, instanceId, session));
		
		server.listen(port, '127.0.0.1');
		this.servers.set(instanceId, { server, port });
		
		// Initialize app state
		this.appStates.set(instanceId, {
			status: 'ready',
			analysis: null,
			fixInProgress: false,
			lastError: null
		});

		return `http://127.0.0.1:${port}`;
	}

	async close(instanceId) {
		const serverInfo = this.servers.get(instanceId);
		if (serverInfo) {
			serverInfo.server.close();
			this.servers.delete(instanceId);
		}
		this.appStates.delete(instanceId);
	}

	async findAvailablePort() {
		return new Promise((resolve) => {
			const server = http.createServer();
			server.listen(0, '127.0.0.1', () => {
				const port = server.address().port;
				server.close(() => resolve(port));
			});
		});
	}

	async handleRequest(req, res, instanceId, session) {
		res.setHeader('Content-Type', 'text/html; charset=utf-8');
		res.setHeader('Access-Control-Allow-Origin', '*');

		if (req.method === 'GET' && req.url === '/') {
			const html = this.getMainHTML(instanceId);
			res.writeHead(200);
			res.end(html);
			return;
		}

		if (req.method === 'POST' && req.url === '/api/analyze') {
			let body = '';
			req.on('data', chunk => body += chunk);
			req.on('end', async () => {
				try {
					const input = JSON.parse(body);
					const result = await this.analyzeTest(instanceId, input);
					res.writeHead(200, { 'Content-Type': 'application/json' });
					res.end(JSON.stringify(result));
				} catch (error) {
					res.writeHead(400, { 'Content-Type': 'application/json' });
					res.end(JSON.stringify({ error: error.message }));
				}
			});
			return;
		}

		if (req.method === 'GET' && req.url === '/api/status') {
			const state = this.appStates.get(instanceId);
			res.writeHead(200, { 'Content-Type': 'application/json' });
			res.end(JSON.stringify(state));
			return;
		}

		res.writeHead(404);
		res.end('Not found');
	}

	async analyzeTest(instanceId, input) {
		const { csprojPath, testName, testOutput } = input;
		
		if (!csprojPath) {
			throw new CanvasError('MISSING_INPUT', 'csprojPath is required');
		}
		if (!testName) {
			throw new CanvasError('MISSING_INPUT', 'testName is required');
		}

		const state = this.appStates.get(instanceId);
		if (state) {
			state.status = 'analyzing';
			state.analysis = {
				testName,
				csprojPath,
				testOutput: testOutput || '',
				timestamp: new Date().toISOString(),
				findings: [
					'Test analysis initiated.',
					'Review the test name and error output.',
					'Check sample-data/20261127 directory for test data sources.',
					'Examine the LegacySacramentImport project for related import logic.',
					'Focus on data validation and mapping in the import code.'
				]
			};
		}

		return {
			success: true,
			analysis: {
				testName,
				findings: [
					'Test case identified: ' + testName,
					'Next step: Review the failing test method in the source code',
					'Check sample-data directory for test fixtures',
					'Examine import logic in LegacySacramentImport project',
					'Look for data transformation issues or missing validations'
				],
				recommendation: 'Open the test file to understand the expected behavior, then trace through the import logic to identify the failure point.'
			}
		};
	}

	async runFix(instanceId, input) {
		const { csprojPath, fixSummary } = input;
		
		if (!csprojPath) {
			throw new CanvasError('MISSING_INPUT', 'csprojPath is required');
		}
		if (!fixSummary) {
			throw new CanvasError('MISSING_INPUT', 'fixSummary is required');
		}

		const state = this.appStates.get(instanceId);
		if (state) {
			state.status = 'fixing';
			state.fixInProgress = true;
		}

		return {
			success: true,
			message: 'Fix workflow initiated',
			steps: [
				'1. Review the fix summary and plan changes',
				'2. Modify source code in LegacySacramentImport project',
				'3. Do NOT modify .srdb files directly',
				'4. Run tests to verify the fix works',
				'5. Ensure no data loss occurs during import/merge',
				'6. Validate related test cases still pass'
			],
			reminder: 'Remember: Changes should be made to the LegacySacramentImport program, not the test files or database files.'
		};
	}

	getMainHTML(instanceId) {
		return `<!DOCTYPE html>
<html lang="en">
<head>
	<meta charset="UTF-8">
	<meta name="viewport" content="width=device-width, initial-scale=1.0">
	<title>Fix SRDB Tests</title>
	<style>
		* {
			margin: 0;
			padding: 0;
			box-sizing: border-box;
		}
		body {
			font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Oxygen, Ubuntu, Cantarell, sans-serif;
			background: #f5f5f5;
			color: #333;
			padding: 20px;
		}
		.container {
			max-width: 900px;
			margin: 0 auto;
			background: white;
			border-radius: 8px;
			padding: 30px;
			box-shadow: 0 2px 8px rgba(0,0,0,0.1);
		}
		h1 {
			color: #2c3e50;
			margin-bottom: 10px;
			font-size: 28px;
		}
		.subtitle {
			color: #7f8c8d;
			margin-bottom: 25px;
			font-size: 14px;
		}
		.section {
			margin-bottom: 25px;
		}
		.section h2 {
			color: #34495e;
			font-size: 18px;
			margin-bottom: 12px;
			border-bottom: 2px solid #ecf0f1;
			padding-bottom: 8px;
		}
		label {
			display: block;
			margin-bottom: 8px;
			font-weight: 500;
			color: #2c3e50;
			font-size: 14px;
		}
		input, textarea {
			width: 100%;
			padding: 10px 12px;
			margin-bottom: 12px;
			border: 1px solid #bdc3c7;
			border-radius: 4px;
			font-family: inherit;
			font-size: 14px;
		}
		input:focus, textarea:focus {
			outline: none;
			border-color: #3498db;
			box-shadow: 0 0 0 3px rgba(52, 152, 219, 0.1);
		}
		textarea {
			resize: vertical;
			min-height: 100px;
			font-family: 'Courier New', monospace;
		}
		button {
			background: #3498db;
			color: white;
			padding: 10px 20px;
			border: none;
			border-radius: 4px;
			cursor: pointer;
			font-weight: 500;
			font-size: 14px;
			transition: background 0.2s;
		}
		button:hover {
			background: #2980b9;
		}
		button:active {
			transform: translateY(1px);
		}
		.status-box {
			background: #ecf0f1;
			border-left: 4px solid #3498db;
			padding: 12px;
			border-radius: 4px;
			margin-bottom: 15px;
			font-size: 13px;
			color: #2c3e50;
		}
		.guidelines {
			background: #fff3cd;
			border-left: 4px solid #ffc107;
			padding: 12px;
			border-radius: 4px;
			margin-top: 15px;
			font-size: 13px;
			color: #856404;
		}
		.guidelines strong {
			display: block;
			margin-bottom: 8px;
		}
		.guidelines ul {
			margin-left: 20px;
			margin-top: 8px;
		}
		.guidelines li {
			margin-bottom: 6px;
		}
		.info-grid {
			display: grid;
			grid-template-columns: 1fr 1fr;
			gap: 15px;
			margin-bottom: 20px;
		}
		.info-card {
			background: #f8f9fa;
			padding: 12px;
			border-radius: 4px;
			font-size: 13px;
			border: 1px solid #e9ecef;
		}
		.info-card strong {
			color: #2c3e50;
		}
		code {
			background: #f4f4f4;
			padding: 2px 6px;
			border-radius: 3px;
			font-family: 'Courier New', monospace;
			font-size: 12px;
		}
	</style>
</head>
<body>
	<div class="container">
		<h1>🔧 Fix SRDB Unit Tests</h1>
		<p class="subtitle">Diagnose and fix failing tests for the Sacramental Records import process</p>

		<div class="status-box">
			<strong>Status:</strong> Ready to analyze test failures
		</div>

		<div class="section">
			<h2>Test Information</h2>
			<label for="csprojPath">Project File (.csproj)</label>
			<input 
				type="text" 
				id="csprojPath" 
				placeholder="e.g., src/LegacySacramentImport/LegacySacramentImport.csproj or src/SacramentalRecords.App.Tests/SacramentalRecords.App.Tests.csproj"
			>

			<label for="testName">Test Name</label>
			<input 
				type="text" 
				id="testName" 
				placeholder="e.g., MergeSampleDataTests.EileenEastHasABaptismalNameListedInHerBaptismSacrament"
			>

			<label for="testOutput">Test Output / Error Message (Optional)</label>
			<textarea 
				id="testOutput" 
				placeholder="Paste the test output or error message here if available..."
			></textarea>

			<button onclick="analyzeTest()">📊 Analyze Test Failure</button>
		</div>

		<div class="section">
			<h2>Fix Implementation</h2>
			<label for="fixSummary">Fix Summary</label>
			<textarea 
				id="fixSummary" 
				placeholder="Describe the changes you plan to make (e.g., 'Modify PdsImport.cs to preserve year-only dates in baptismal records')"
			></textarea>

			<button onclick="runFix()">▶️ Run Fix</button>

			<div class="guidelines">
				<strong>⚠️ Important Guidelines:</strong>
				<ul>
					<li><strong>DO NOT</strong> modify the .srdb database files directly</li>
					<li><strong>DO NOT</strong> change the unit tests (they are correct)</li>
					<li><strong>DO</strong> modify the LegacySacramentImport program source code</li>
					<li><strong>DO</strong> analyze sample-data/20261127 directory for test fixtures</li>
					<li><strong>DO</strong> ensure no data loss during import/merge operations</li>
					<li><strong>DO</strong> verify related tests still pass after changes</li>
				</ul>
			</div>
		</div>

		<div class="section">
			<h2>Key Resources</h2>
			<div class="info-grid">
				<div class="info-card">
					<strong>Test Files:</strong>
					<div style="margin-top: 6px;">
						<div>• MergeSampleDataTests.cs</div>
						<div>• PdsImportTests.cs</div>
						<div>• LegacySacramentImportTests.cs</div>
					</div>
				</div>
				<div class="info-card">
					<strong>Source Data:</strong>
					<div style="margin-top: 6px;">
						<div>• sample-data/20261127/</div>
						<div>• MemberRecords.srdb</div>
						<div>• Import fixtures</div>
					</div>
				</div>
				<div class="info-card">
					<strong>Import Code:</strong>
					<div style="margin-top: 6px;">
						<div>• PdsImport.cs</div>
						<div>• FlocknoteExchange.cs</div>
						<div>• Program.cs</div>
					</div>
				</div>
				<div class="info-card">
					<strong>Domain:</strong>
					<div style="margin-top: 6px;">
						<div>• Person</div>
						<div>• SacramentRecord</div>
						<div>• Merge logic</div>
					</div>
				</div>
			</div>
		</div>

		<div id="result"></div>
	</div>

	<script>
		async function analyzeTest() {
			const csprojPath = document.getElementById('csprojPath').value;
			const testName = document.getElementById('testName').value;
			const testOutput = document.getElementById('testOutput').value;

			if (!csprojPath || !testName) {
				alert('Please fill in both Project File and Test Name');
				return;
			}

			const resultDiv = document.getElementById('result');
			resultDiv.innerHTML = '<div class="status-box">Analyzing test failure...</div>';

			try {
				const response = await fetch('/api/analyze', {
					method: 'POST',
					headers: { 'Content-Type': 'application/json' },
					body: JSON.stringify({ csprojPath, testName, testOutput })
				});

				const data = await response.json();
				if (data.error) {
					resultDiv.innerHTML = \`<div class="status-box" style="border-left-color: #e74c3c; background: #fadbd8;"><strong>Error:</strong> \${escapeHtml(data.error)}</div>\`;
					return;
				}

				const findings = (data.analysis?.findings || []).map(f => \`<li>\${escapeHtml(f)}</li>\`).join('');
				resultDiv.innerHTML = \`
					<div class="section">
						<h2>Analysis Results</h2>
						<div class="status-box">
							<strong>Test:</strong> \${escapeHtml(testName)}
						</div>
						<h3 style="margin-top: 15px; margin-bottom: 10px; color: #2c3e50;">Findings:</h3>
						<ul style="margin-left: 20px;">
							\${findings}
						</ul>
						<p style="margin-top: 15px; color: #7f8c8d; font-size: 13px;">
							<strong>Recommendation:</strong> \${escapeHtml(data.analysis?.recommendation || 'Review the test and import logic carefully.')}
						</p>
					</div>
				\`;
			} catch (error) {
				resultDiv.innerHTML = \`<div class="status-box" style="border-left-color: #e74c3c; background: #fadbd8;"><strong>Error:</strong> \${escapeHtml(error.message)}</div>\`;
			}
		}

		async function runFix() {
			const csprojPath = document.getElementById('csprojPath').value;
			const fixSummary = document.getElementById('fixSummary').value;

			if (!csprojPath || !fixSummary) {
				alert('Please fill in both Project File and Fix Summary');
				return;
			}

			const resultDiv = document.getElementById('result');
			resultDiv.innerHTML = '<div class="status-box">Initiating fix workflow...</div>';

			try {
				const response = await fetch('/api/analyze', {
					method: 'POST',
					headers: { 'Content-Type': 'application/json' },
					body: JSON.stringify({ csprojPath, fixSummary })
				});

				const data = await response.json();
				const steps = (data.steps || []).map(s => \`<li>\${escapeHtml(s)}</li>\`).join('');
				resultDiv.innerHTML = \`
					<div class="section">
						<h2>Fix Workflow Started</h2>
						<div class="status-box" style="border-left-color: #27ae60; background: #d5f4e6;">
							<strong>✓ Workflow initiated</strong>
						</div>
						<h3 style="margin-top: 15px; margin-bottom: 10px; color: #2c3e50;">Steps:</h3>
						<ol style="margin-left: 20px;">
							\${steps}
						</ol>
						<p style="margin-top: 15px; color: #7f8c8d; font-size: 13px;">
							<strong>Reminder:</strong> \${escapeHtml(data.reminder || '')}
						</p>
					</div>
				\`;
			} catch (error) {
				resultDiv.innerHTML = \`<div class="status-box" style="border-left-color: #e74c3c; background: #fadbd8;"><strong>Error:</strong> \${escapeHtml(error.message)}</div>\`;
			}
		}

		function escapeHtml(text) {
			const div = document.createElement('div');
			div.textContent = text;
			return div.innerHTML;
		}
	</script>
</body>
</html>`;
	}
}
