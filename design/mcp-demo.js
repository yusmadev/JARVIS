// Serveur MCP minimal en stdio : sert à vérifier le client de Jarvis.
// Lancer : bun design/mcp-demo.js
const tools = [
  {
    name: "echo",
    description: "Répète le texte reçu (test du connecteur).",
    inputSchema: {
      type: "object",
      properties: { texte: { type: "string", description: "Texte à répéter." } },
      required: ["texte"],
    },
  },
  {
    name: "heure",
    description: "Donne l'heure locale de l'ordinateur.",
    inputSchema: { type: "object", properties: {}, required: [] },
  },
];

const send = (message) => process.stdout.write(JSON.stringify(message) + "\n");
const reply = (id, result) => send({ jsonrpc: "2.0", id, result });

let buffer = "";
process.stdin.setEncoding("utf8");
process.stdin.on("data", (chunk) => {
  buffer += chunk;
  let index;
  while ((index = buffer.indexOf("\n")) >= 0) {
    const line = buffer.slice(0, index).trim();
    buffer = buffer.slice(index + 1);
    if (!line) continue;

    let message;
    try {
      message = JSON.parse(line);
    } catch {
      continue;
    }
    if (message.id === undefined) continue;

    switch (message.method) {
      case "initialize":
        reply(message.id, {
          protocolVersion: "2024-11-05",
          capabilities: { tools: {} },
          serverInfo: { name: "demo", version: "1.0" },
        });
        break;
      case "tools/list":
        reply(message.id, { tools });
        break;
      case "tools/call": {
        const name = message.params?.name;
        const args = message.params?.arguments ?? {};
        if (name === "echo") {
          reply(message.id, { content: [{ type: "text", text: "écho : " + (args.texte ?? "") }] });
        } else if (name === "heure") {
          reply(message.id, {
            content: [{ type: "text", text: "il est " + new Date().toLocaleTimeString("fr-FR") }],
          });
        } else {
          reply(message.id, {
            content: [{ type: "text", text: "outil inconnu" }],
            isError: true,
          });
        }
        break;
      }
      default:
        send({ jsonrpc: "2.0", id: message.id, error: { code: -32601, message: "méthode inconnue" } });
    }
  }
});
