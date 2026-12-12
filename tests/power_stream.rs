#![cfg(feature = "full")]

use std::process::{Command, Stdio};

#[test]
fn power_stream_does_not_publish_identity_or_fabricate_power() {
    // 使用明确不存在的测试端口，不访问真实电源。
    let output = Command::new(env!("CARGO_BIN_EXE_wattson"))
        .args(["power-stream", "--port", "WattsonNonexistentTestPort"])
        .stdin(Stdio::null())
        .output()
        .unwrap();
    assert!(
        output.status.success(),
        "{}",
        String::from_utf8_lossy(&output.stderr)
    );
    let line = String::from_utf8(output.stdout).unwrap();
    let value: serde_json::Value = serde_json::from_str(line.lines().next().unwrap()).unwrap();
    assert_eq!(
        value,
        serde_json::json!({"connected":false,"watts":null,"age_ms":null})
    );
}
