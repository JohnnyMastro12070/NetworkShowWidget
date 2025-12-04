const os = require("os");
const fs = require("fs");
const path = require("path");

function showIPs() {
    const nets = os.networkInterfaces();
    const result = {};

    for (const name of Object.keys(nets)) {
        for (const net of nets[name]) {
            if (net.family === "IPv4" && !net.internal) {
                result[name] = net.address;
            }
        }
    }

    // Ensure folder exists
    const folder = "C:\\NetworkShow";
    if (!fs.existsSync(folder)) {
        fs.mkdirSync(folder, { recursive: true });
    }

    // Save file to C:\NetworkShow
    const file = path.join(folder, "ip_data.json");
	
	 // If no result, write "Waiting results"
    if (Object.keys(result).length === 0) {
        fs.writeFileSync(file, JSON.stringify({ status: "Waiting results" }, null, 2));
        return;
    }
	
    fs.writeFileSync(file, JSON.stringify(result, null, 2));

    console.clear();
    console.log("=== Your Local IP Addresses ===");
    for (const name in result) {
        console.log(`${name}: ${result[name]}`);
    }
}

showIPs();
setInterval(showIPs, 30000);
