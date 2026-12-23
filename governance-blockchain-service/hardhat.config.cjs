require("@nomicfoundation/hardhat-toolbox");

/** @type import('hardhat/config').HardhatUserConfig */
module.exports = {
  solidity: {
    version: "0.8.20",
    settings: {
      optimizer: {
        enabled: true,
        runs: 200,
      },
    },
  },
  networks: {
    hardhat: {},
    besu: {
      url: process.env.BESU_RPC_URL || "http://127.0.0.1:8545",
      chainId: 1337,
      gasPrice: 0,
      accounts: process.env.BESU_DEPLOYER_PRIVATE_KEY
        ? [process.env.BESU_DEPLOYER_PRIVATE_KEY]
        : [], // set BESU_DEPLOYER_PRIVATE_KEY; no key is stored in this file
    },
    besu_local: {
      url: process.env.BESU_RPC_URL || "http://127.0.0.1:8545",
      chainId: 1337,
      gasPrice: 0,
      accounts: process.env.BESU_DEPLOYER_PRIVATE_KEY
        ? [process.env.BESU_DEPLOYER_PRIVATE_KEY]
        : [], // set BESU_DEPLOYER_PRIVATE_KEY; no key is stored in this file
    },
  },
  paths: {
    sources: "./contracts",
    tests: "./tests/contracts",
    cache: "./cache",
    artifacts: "./artifacts",
  },
};
